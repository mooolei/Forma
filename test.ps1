#Requires -Version 7.2
[CmdletBinding()]
param([ValidateSet('Unit','Desktop','Browser')][string]$Suite = 'Unit')
$ErrorActionPreference = 'Stop'
$build = Join-Path $PSScriptRoot 'src/build.ps1'
$directory = Join-Path $PSScriptRoot '验证'
$cases = @('unit')
if ($Suite -eq 'Browser') {
    & $build -WebTests
    $directory = Join-Path $PSScriptRoot '测试环境'
    $cases = @('live web')
} else {
    & $build -Tests
    if ($Suite -eq 'Desktop') {
        $cases += @('live stack', 'live loans', 'live purpose', 'live e2e geometry long', 'live motion long', 'ui', 'host', 'quick', 'preflight', 'split')
    }
}
$exe = Join-Path $directory 'Forma.Tests.exe'
$log = Join-Path $directory '测试.txt'
foreach ($case in $cases) {
    $p = Start-Process -FilePath $exe -WorkingDirectory $directory -ArgumentList $case -PassThru -Wait -WindowStyle Hidden
    $label = $case.Replace(' ', '-')
    $out = Join-Path $directory ($label + '.txt')
    if (!(Test-Path -LiteralPath $log)) { throw "Test did not produce a report ($case)" }
    Copy-Item -LiteralPath $log -Destination $out -Force
    $lines = Get-Content -LiteralPath $out -Encoding utf8
    if ($p.ExitCode -ne 0 -or $lines[-1] -ne '完成') {
        $lines | Select-Object -Last 12 | Write-Output
        throw "Test failed ($case). See $out"
    }
    $passed = @($lines | Where-Object { $_ -like '通过  *' }).Count
    Write-Output "PASS  $case  ($passed checks)"
}
