param([string]$Endpoint = 'https://localhost:7238/mcp')

$ErrorActionPreference = 'Stop'
$headers = @{ Accept = 'application/json, text/event-stream' }

function Invoke-Mcp($Message) {
    $body = $Message | ConvertTo-Json -Depth 10 -Compress
    $response = Invoke-WebRequest -Uri $Endpoint -Method Post -Headers $headers -ContentType application/json -Body $body
    if ($response.Headers['Mcp-Session-Id']) {
        $headers['Mcp-Session-Id'] = @($response.Headers['Mcp-Session-Id'])[0]
    }
    if ($response.Content -match '(?m)^data: (.*)$') {
        return $Matches[1] | ConvertFrom-Json
    }
    if ($response.Content) {
        return $response.Content | ConvertFrom-Json
    }
}

$init = Invoke-Mcp @{ jsonrpc = '2.0'; id = 1; method = 'initialize'; params = @{
    protocolVersion = '2025-03-26'
    capabilities = @{}
    clientInfo = @{ name = 'Biblioteca verification'; version = '1.0' }
} }
$headers['MCP-Protocol-Version'] = $init.result.protocolVersion
Invoke-Mcp @{ jsonrpc = '2.0'; method = 'notifications/initialized' }

$list = Invoke-Mcp @{ jsonrpc = '2.0'; id = 2; method = 'tools/list' }
$actual = @($list.result.tools)
$baseline = (Get-Content "$PSScriptRoot/tools.json" -Raw | ConvertFrom-Json).result.tools
$variants = Get-Content "$PSScriptRoot/variants.json" -Raw | ConvertFrom-Json
$scores = (Get-Content "$PSScriptRoot/results.json" -Raw | ConvertFrom-Json).results
$winner = @('C1', 'C2', 'C3') | Where-Object {
    $scores.$_.correct -eq [Math]::Max($scores.C1.correct, [Math]::Max($scores.C2.correct, $scores.C3.correct))
} | Select-Object -First 1
foreach ($tool in $baseline) {
    $installed = $actual | Where-Object name -EQ $tool.name
    $expectedDescription = if ($winner -eq 'C1') { $tool.description } else { $variants.$winner.($tool.name) }
    if ($installed.description -cne $expectedDescription) { throw "Descriere incorectă pentru $($tool.name)" }
}
if ($actual.Count -ne ($baseline.Count + 1) -or 'books_by_year' -notin $actual.name) {
    throw 'Lipsește tool-ul nou din lista MCP.'
}

foreach ($year in 1933, 9999) {
    $reply = Invoke-Mcp @{ jsonrpc = '2.0'; id = $year; method = 'tools/call'; params = @{
        name = 'books_by_year'
        arguments = @{ year = $year }
    } }
    if ($reply.error -or $reply.result.isError) { throw ($reply | ConvertTo-Json -Depth 10) }
    $books = @($reply.result.content | Where-Object type -eq 'text' | ForEach-Object {
        $_.text | ConvertFrom-Json
    })
    if (($year -eq 1933 -and $books.Count -eq 0) -or ($year -eq 9999 -and $books.Count -ne 0) -or
        $books.Count -gt 10 -or ($books | Where-Object year -ne $year)) {
        throw "Rezultat neașteptat pentru $year."
    }
    "$year -> $($books.Count) cărți"
    $books | Select-Object Title, Year
}
