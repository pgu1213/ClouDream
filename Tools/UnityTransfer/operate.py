"""Route all Unity imports, scene actions and validations through the actual pinned Unity MCP server."""

from pathlib import Path
import argparse
import json
from mcp_client import UnityMcp

INSTANCE = 'testCloud@11e57f70ccad0136'
SOURCE = Path(__file__).parent / 'Unity'


def result(value):
    """Print compact native MCP structured results without losing editor diagnostics."""
    structured = value.get('structuredContent')
    if structured is None:
        structured = value
    print(json.dumps(structured, ensure_ascii=False, indent=2))


def main():
    """Deploy source through the Editor, or run one explicit MCP tool action."""
    parser = argparse.ArgumentParser()
    parser.add_argument('action', choices=['deploy', 'eval', 'console', 'play', 'stop'])
    parser.add_argument('code', nargs='?')
    parser.add_argument('--code-file')
    args = parser.parse_args()
    client = UnityMcp(instance=INSTANCE)
    if args.action == 'deploy':
        statements = []
        for path in SOURCE.rglob('*'):
            if not path.is_file():
                continue
            relative = path.relative_to(SOURCE)
            destination = 'Assets/CloudVolumeTransfer/'
            if path.suffix == '.cs':
                destination += relative.as_posix()
            else:
                destination += 'Shaders/' + path.name
            statements.append('System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(' + json.dumps(destination) + '));')
            statements.append('System.IO.File.Copy(' + json.dumps(path.as_posix()) + ', ' + json.dumps(destination) + ', true);')
        statements.append('UnityEditor.AssetDatabase.Refresh();')
        statements.append('return "Cloud transfer sources deployed through Unity MCP";')
        result(client.call('execute_code', dict(action='execute', code='\n'.join(statements))))
    elif args.action == 'eval':
        code = args.code
        if args.code_file:
            code = Path(args.code_file).read_text(encoding='utf-8')
        result(client.call('execute_code', dict(action='execute', code=code)))
    elif args.action == 'console':
        result(client.call('read_console', dict(action='get', types=['error', 'warning'], count=15, include_stacktrace=True)))
    else:
        result(client.call('manage_editor', dict(action=args.action)))


if __name__ == '__main__':
    main()
