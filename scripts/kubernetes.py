#!/usr/bin/env python3
"""Render a Kubernetes List from the same unexpanded Compose service definitions."""
import json
import re
import subprocess

SERVICES = json.loads(subprocess.check_output([
    'docker', 'compose', '-f', 'compose.yaml', 'config', '--no-interpolate', '--format', 'json'
]))['services']
PORTS = {'rabbitmq': [5672], 'redis': [6379], 'seaweedfs': [8333], 'gateway': [80],
         'lgtm': [3000,4317,4318]}
MOUNT = {'rabbitmq':'/var/lib/rabbitmq','seaweedfs':'/data','lgtm':'/data'}
output = []


def emit(kind, name, spec):
    version = 'apps/v1' if kind in ('Deployment','StatefulSet') else 'v1'
    output.append(dict(apiVersion=version, kind=kind, metadata=dict(name=name,namespace='rewear'),spec=spec))


def environment(values):
    result = []
    for name,value in values.items():
        variables = re.findall(r'\$\{(\w+)\}',value)
        if not variables:
            result.append(dict(name=name,value=value))
            continue
        for key in variables:
            alias = name if value=='${'+key+'}' else 'SECRET_'+key
            if not any(item['name']==alias for item in result):
                ref = dict(name='rewear-secrets',key=key)
                result.append(dict(name=alias,valueFrom=dict(secretKeyRef=ref)))
            value = value.replace('${'+key+'}','$('+alias+')')
        if alias!=name:
            result.append(dict(name=name,value=value))
    return result


def workload(name, service):
    db = name.endswith('-db')
    volume = '/var/lib/postgresql/data' if db else MOUNT.get(name)
    labels = {'app':name}
    ports = PORTS.get(name,[5432 if db else 8080])
    endpoints = [dict(name=f'tcp-{port}',port=port) for port in ports]
    emit('Service',name,dict(selector=labels,ports=endpoints))
    if volume:
        emit('Service',name+'-headless',dict(clusterIP='None',selector=labels,ports=endpoints))
    pod = dict(enableServiceLinks=False,automountServiceAccountToken=False)
    env = service.get('environment',{}).copy()
    if db:
        env['PGDATA']=volume+'/pgdata'
    if name=='seaweedfs':
        # The S3 endpoint must be reachable before the Service has ready endpoints.
        service['command']=['-ip=127.0.0.1' if v=='-ip=seaweedfs' else v for v in service['command']]
    limits = {'lgtm':1600,'rabbitmq':512,'seaweedfs':512,'gateway':96,'redis':128,
              'auth':128,'notification':128,'image':512,'catalog':512}
    limit = limits.get(name,192 if db else 320)
    container = dict(name=name,image=service['image'],imagePullPolicy='IfNotPresent',
        env=environment(env),resources=dict(requests=dict(cpu='50m',memory=f'{min(128,limit//3)}Mi'),
        limits=dict(cpu='2' if name=='lgtm' else '1',memory=f'{limit}Mi')))
    if 'command' in service:
        container['args']=service['command']
    if volume:
        container['volumeMounts']=[dict(name='store',mountPath=volume)]
    if ports[0]==8080:
        wait = f'until pg_isready -h {name}-db -U {name} -d {name}_db; do sleep 2; done'
        if name=='image':
            wait += '; until nc -z seaweedfs 8333; do sleep 2; done'
        pod['initContainers']=[dict(name='wait-for-store',image=SERVICES[name+'-db']['image'],
            command=['sh','-ec',wait],resources=dict(requests=dict(cpu='10m',memory='16Mi'),
            limits=dict(cpu='200m',memory='64Mi')))]
        private = name=='auth'
        filename = 'private.pem' if private else 'public.pem'
        source = dict(secret=dict(secretName='rewear-rsa')) if private else dict(configMap=dict(name='rewear-public'))
        pod['volumes']=[dict(name='key',**source)]
        container['volumeMounts']=[dict(name='key',mountPath='/'+filename,subPath=filename,readOnly=True)]
    for probe in ['startup','readiness','liveness']:
        check = dict(tcpSocket=dict(port=ports[0]))
        if ports[0]==8080:
            route = '/health/live' if probe=='liveness' else '/health/ready'
            check = dict(httpGet=dict(path=route,port=8080))
        elif name=='gateway':
            check = dict(httpGet=dict(path='/',port=80))
        elif name=='lgtm' and probe!='liveness':
            check = {'exec':{'command':['/otel-lgtm/docker/healthcheck.sh']}}
        elif db:
            check = {'exec':{'command':['pg_isready','-U',env['POSTGRES_USER'],'-d',env['POSTGRES_DB']]}}
        container[probe+'Probe']=dict(**check,periodSeconds=3 if probe=='startup' else 10,
            timeoutSeconds=4,failureThreshold=60 if probe=='startup' else 4)
    pod['containers']=[container]
    spec = dict(replicas=1,selector=dict(matchLabels=labels),template=dict(metadata=dict(labels=labels),spec=pod))
    if volume:
        spec['serviceName']=name+'-headless'
        claim = dict(accessModes=['ReadWriteOnce'],resources=dict(requests=dict(storage='4Gi' if name=='lgtm' else '1Gi')))
        spec['volumeClaimTemplates']=[dict(metadata=dict(name='store'),spec=claim)]
    else:
        spec['strategy']={'type':'Recreate'}
    emit('StatefulSet' if volume else 'Deployment',name,spec)


for service_name, config in SERVICES.items():
    workload(service_name,config)
print(json.dumps(dict(apiVersion='v1',kind='List',items=output),indent=2))
