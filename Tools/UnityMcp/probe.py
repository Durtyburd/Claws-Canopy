"""Read-only discovery and console check using the shared Unity relay client."""
import argparse
import json
from client import UnityClient


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project')
    parser.add_argument('--instance')
    parser.add_argument('--timeout', type=float, default=25)
    parser.add_argument('--describe')
    parser.add_argument('--read-console', action='store_true')
    args = parser.parse_args()
    with UnityClient(args.project, args.instance, args.timeout) as client:
        print('INITIALIZE', json.dumps(client.initialized), flush=True)
        tools = client.request('tools/list', {}).get('tools', [])
        print('TOOLS', len(tools), json.dumps([tool['name'] for tool in tools]), flush=True)
        for tool in tools:
            if tool['name'] == args.describe:
                print('SCHEMA', json.dumps(tool))
        if args.read_console and any(tool['name'] == 'Unity_GetConsoleLogs' for tool in tools):
            result = client.request('tools/call', {'name': 'Unity_GetConsoleLogs',
                'arguments': {'maxEntries': 3, 'includeStackTrace': False, 'logTypes': 'Error'}})
            print('CONSOLE', json.dumps(result), flush=True)


if __name__ == '__main__':
    main()
