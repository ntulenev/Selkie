#requires -Version 7.3
[CmdletBinding()]
param(
    [ValidateRange(1,65535)][int]$Port = 5077,
    [string]$From = 'USD',
    [string]$To = 'GBP'
)

$ErrorActionPreference = 'Stop'
$root = "http://127.0.0.1:$Port"
$headers = @{ Accept = 'application/json, text/event-stream' }

function Invoke-LabRequest([hashtable]$Message) {
    $body = $Message + @{ jsonrpc = '2.0' } | ConvertTo-Json -Depth 10 -Compress
    $response = Invoke-WebRequest -Method Post -Uri "$root/mcp" -Headers $headers -Body $body `
        -ContentType 'application/json' -TimeoutSec 20
    if ($response.Headers['Mcp-Session-Id']) {
        $headers['Mcp-Session-Id'] = $response.Headers['Mcp-Session-Id'][0]
    }
    if (!$Message.ContainsKey('id')) { return }
    $content = $response.Content
    if ($content -is [byte[]]) { $content = [Text.Encoding]::UTF8.GetString($content) }
    if ($response.Headers['Content-Type'] -like 'text/event-stream*') {
        $messages = $content -split "\r?\n" | Where-Object { $_ -like 'data:*' } |
            ForEach-Object { $_.Substring(5) | ConvertFrom-Json }
        $reply = $messages | Where-Object id -eq $Message.id | Select-Object -Last 1
    } else {
        $reply = $content | ConvertFrom-Json
    }
    if (!$reply -or $reply.id -ne $Message.id) { throw 'Missing MCP response.' }
    if ($reply.error) { throw $reply.error.message }
    return $reply.result
}

$session = Invoke-LabRequest @{
    id = 1
    method = 'initialize'
    params = @{
        protocolVersion = '2025-11-25'
        capabilities = @{}
        clientInfo = @{ name = 'SelkieLab'; version = '1.0.0' }
    }
}
$headers['MCP-Protocol-Version'] = $session.protocolVersion
Invoke-LabRequest @{ method = 'notifications/initialized' }
$list = Invoke-LabRequest @{ id = 2; method = 'tools/list'; params = @{} }
if ('get_rate' -notin $list.tools.name) { throw 'The server did not advertise get_rate.' }
$quote = Invoke-LabRequest @{
    id = 3
    method = 'tools/call'
    params = @{ name = 'get_rate'; arguments = @{ from = $From; to = $To } }
}
if ($quote.isError) { throw ($quote.content.text -join ' ') }
$quote.content.text
