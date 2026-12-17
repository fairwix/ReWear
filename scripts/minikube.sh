#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
profile=rewear
export KUBECONFIG="$PWD/.local-go/kubeconfig" MINIKUBE_HOME="$PWD/.local-go/minikube-data"
export PATH="$PWD/.local-go:$PATH"
mkdir -p "$MINIKUBE_HOME"
./scripts/setup.sh
if ! minikube -p "$profile" status >/dev/null 2>&1; then
  minikube start -p "$profile" --driver=docker --memory=4300mb --cpus=4 --keep-context --kubernetes-version=v1.35.0
fi
kube() { kubectl --context="$profile" -n rewear "$@"; }
if [[ ${1:-} != --apply-only ]]; then
  ./scripts/stack pull --ignore-buildable
  ./scripts/stack build
  while read -r image; do minikube -p "$profile" image load --daemon "$image"; done < <(./scripts/stack config --images | sort -u)
fi
kube create namespace rewear --dry-run=client -o yaml | kube apply -f -
kube create secret generic rewear-secrets --from-env-file=.local-go/services.env --dry-run=client -o yaml | kube apply -f -
kube create secret generic rewear-rsa --from-file=.local-go/private.pem --dry-run=client -o yaml | kube apply -f -
kube create configmap rewear-public --from-file=.local-go/public.pem --dry-run=client -o yaml | kube apply -f -
python3 scripts/kubernetes.py | kube apply -f -
kube rollout status statefulset --timeout=300s
kube rollout status deployment --timeout=300s
kube get pods,pvc
