"""Use the user's running local Unity MCP server when its tools are not surfaced in this chat."""

import argparse
import json
import urllib.request
from pathlib import Path


class UnityMcp:
    """Maintain one explicit MCP session and optional Unity instance routing per invocation."""

    def __init__(self, url='http://127.0.0.1:8080/mcp', instance=None):
        """Negotiate the protocol without starting or modifying an Editor."""
        self.url = url
        self.session = None
        self.sequence = 0
        self.protocol = '2024-11-05'
        self.initial = self.rpc('initialize', dict(protocolVersion=self.protocol,
            capabilities={}, clientInfo=dict(name='Codex-cloud-transfer', version='1.0')))
        self.protocol = self.initial.get('protocolVersion', self.protocol)
        self.notify('notifications/initialized', {})
        if instance:
            self.call('set_active_instance', dict(instance=instance))

    def request(self, message):
        """Read JSON or streamable-HTTP event results from the local MCP endpoint."""
        headers = {'Content-Type': 'application/json', 'Accept': 'application/json, text/event-stream',
                   'MCP-Protocol-Version': self.protocol}
        if self.session:
            headers['Mcp-Session-Id'] = self.session
        request = urllib.request.Request(self.url, json.dumps(message).encode(), headers)
        with urllib.request.urlopen(request, timeout=180) as response:
            self.session = response.headers.get('Mcp-Session-Id', self.session)
            body = response.read().decode('utf-8')
        if not body.strip():
            return None
        if body.lstrip().startswith('{'):
            return json.loads(body)
        events = [json.loads(line[5:].strip()) for line in body.splitlines() if line.startswith('data:')]
        matches = [event for event in events if event.get('id') == message.get('id')]
        if not matches:
            raise RuntimeError('No matching MCP result: ' + body[:500])
        return matches[-1]

    def rpc(self, method, params):
        """Send one MCP request and fail on a JSON-RPC protocol error."""
        self.sequence += 1
        result = self.request(dict(jsonrpc='2.0', id=self.sequence, method=method, params=params))
        if 'error' in result:
            raise RuntimeError(json.dumps(result['error'], ensure_ascii=False))
        return result['result']

    def notify(self, method, params):
        """Complete MCP lifecycle notifications without treating empty responses as tool results."""
        return self.request(dict(jsonrpc='2.0', method=method, params=params))

    def call(self, name, arguments):
        """Execute the actual Unity MCP tool, preserving its native schema and result."""
        return self.rpc('tools/call', dict(name=name, arguments=arguments))


def main():
    """Expose discovery, resource reads and schema-driven calls for auditable local orchestration."""
    parser = argparse.ArgumentParser()
    parser.add_argument('action', choices=['list', 'resources', 'read', 'call'])
    parser.add_argument('target', nargs='?')
    parser.add_argument('--arguments')
    parser.add_argument('--instance')
    parser.add_argument('--output')
    args = parser.parse_args()
    client = UnityMcp(instance=args.instance)
    if args.action == 'list':
        result = client.rpc('tools/list', {})
    elif args.action == 'resources':
        result = client.rpc('resources/list', {})
    elif args.action == 'read':
        result = client.rpc('resources/read', dict(uri=args.target))
    else:
        arguments = {}
        if args.arguments:
            arguments = json.loads(Path(args.arguments).read_text(encoding='utf-8'))
        result = client.call(args.target, arguments)
    if args.output:
        Path(args.output).write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
        print(args.output)
    else:
        print(json.dumps(result, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
