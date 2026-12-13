"""Explicit stdio calls through the installed Unity relay; native Codex MCP is preferred after reload."""
import argparse
import json
from pathlib import Path
import queue
import subprocess
import threading
import time


class UnityClient:
    def __init__(self, project=None, instance=None, timeout=45):
        self.timeout = timeout
        self.messages = queue.Queue()
        relay = Path.home() / '.unity/relay/relay_win.exe'
        project = project or str(Path(__file__).resolve().parents[2])
        route = ['--instance-id', str(instance)] if instance else ['--project-path', project]
        self.process = subprocess.Popen([str(relay), '--mcp', *route], stdin=subprocess.PIPE,
            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, encoding='utf-8', errors='replace')
        threading.Thread(target=self._read, daemon=True).start()
        self.request_id = 0

    def _read(self):
        for line in self.process.stdout:
            try:
                self.messages.put(json.loads(line))
            except json.JSONDecodeError:
                continue

    def send(self, payload):
        self.process.stdin.write(json.dumps({'jsonrpc': '2.0', **payload}) + '\n')
        self.process.stdin.flush()

    def request(self, method, params):
        self.request_id += 1
        request_id = self.request_id
        self.send({'id': request_id, 'method': method, 'params': params})
        end = time.monotonic() + self.timeout
        while time.monotonic() < end:
            try:
                response = self.messages.get(timeout=max(0.01, min(1, end - time.monotonic())))
            except queue.Empty:
                if self.process.poll() is not None:
                    raise RuntimeError('Unity relay exited before replying')
                continue
            if response.get('id') == request_id:
                if 'error' in response:
                    raise RuntimeError(json.dumps(response['error']))
                return response.get('result', {})
        raise TimeoutError('No relay response; check local IPC access and Unity connection approval')

    def __enter__(self):
        self.initialized = self.request('initialize', {'protocolVersion': '2024-11-05', 'capabilities': {},
            'clientInfo': {'name': 'Codex ClawCanopy', 'version': '1.0'}})
        self.send({'method': 'notifications/initialized'})
        return self

    def __exit__(self, *error):
        if self.process.poll() is None:
            self.process.terminate()
        self.process.wait(timeout=5)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--tool', required=True)
    parser.add_argument('--arguments-file', type=Path, required=True)
    parser.add_argument('--timeout', type=float, default=60)
    args = parser.parse_args()
    arguments = json.loads(args.arguments_file.read_text(encoding='utf-8-sig'))
    with UnityClient(timeout=args.timeout) as client:
        definitions = client.request('tools/list', {}).get('tools', [])
        if args.tool not in {tool['name'] for tool in definitions}:
            raise RuntimeError('Requested tool is not currently exposed by Unity')
        result = client.request('tools/call', {'name': args.tool, 'arguments': arguments})
        print(json.dumps(result), flush=True)
        if result.get('isError'):
            raise SystemExit(1)


if __name__ == '__main__':
    main()
