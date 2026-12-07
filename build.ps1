# Build + publish ClaudeUsageMeter vào .\dist, rồi chạy lại.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
Get-Process ClaudeUsageMeter -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
Write-Host "OK -> $PSScriptRoot\dist\ClaudeUsageMeter.exe"
if ($args -notcontains '-NoRun') { Start-Process "$PSScriptRoot\dist\ClaudeUsageMeter.exe" }
