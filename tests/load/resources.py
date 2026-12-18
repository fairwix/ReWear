"""Sample the six app containers from the host, without mounting the Docker socket."""
import csv
import json
import re
import subprocess
import sys
import time
from urllib.request import Request, urlopen

SERVICES = ("auth", "catalog", "cart", "order", "notification", "image")
OTLP = "http://127.0.0.1:14318/v1/metrics"


def memory_bytes(text):
    used = text.split("/")[0].strip()
    match = re.fullmatch(r"([\d.]+)\s*([KMGT]?)(i?)B", used, re.I)
    if not match:
        raise ValueError(f"Unknown memory unit: {used}")
    value, prefix, binary = match.groups()
    scale = 1024 if binary else 1000
    return int(float(value) * scale ** ["", "K", "M", "G", "T"].index(prefix.upper()))


def read_stats():
    names = {f"rewear-load-{service}-1": service for service in SERVICES}
    rows = subprocess.check_output(
        ["docker", "stats", "--no-stream", "--format", "{{json .}}", *names],
        timeout=10, text=True,
    )
    for line in rows.splitlines():
        container = json.loads(line)
        yield (names[container["Name"]], float(container["CPUPerc"].rstrip("%")),
               memory_bytes(container["MemUsage"]))


def push(run, stamp, stats):
    def label(key, value):
        return {"key": key, "value": {"stringValue": value}}

    def gauge(name, index):
        return {"name": name, "gauge": {"dataPoints": [
            {"timeUnixNano": str(stamp), "asDouble": row[index],
             "attributes": [label("testid", run), label("component", row[0])]}
            for row in stats
        ]}}

    body = {"resourceMetrics": [{
        "resource": {"attributes": [label("service.name", "rewear-load")]},
        "scopeMetrics": [{"metrics": [
            gauge("rewear_load_cpu_percent", 1), gauge("rewear_load_memory_bytes", 2),
        ]}],
    }]}
    request = Request(OTLP, data=json.dumps(body).encode(), headers={"Content-Type": "application/json"})
    with urlopen(request, timeout=3) as response:
        if response.status != 200:
            raise OSError("OTLP collector rejected samples")


def sample(run, out, stop):
    warned = False
    with (out / "resources.csv").open("w", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["timestamp_ns", "service", "cpu_percent", "memory_bytes"])
        while not stop.is_set():
            try:
                stats = list(read_stats())
                stamp = time.time_ns()
                writer.writerows((stamp, *row) for row in stats)
                stream.flush()
                push(run, stamp, stats)
            except (OSError, ValueError, KeyError, subprocess.SubprocessError) as err:
                if not warned:
                    print(f"Resource telemetry incomplete: {err}", file=sys.stderr)
                    warned = True
            stop.wait(3)
