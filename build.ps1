#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$GameRoot = $env:KK_GAME_ROOT,
    [switch]$CheckRuntime
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($GameRoot)) {
    throw 'Set KK_GAME_ROOT or pass -GameRoot pointing to the folder containing Koikatu.exe.'
}
$GameRoot = (Get-Item -LiteralPath $GameRoot -ErrorAction Stop).FullName
$references = @(
    'Koikatu_Data\Managed\mscorlib.dll'
    'Koikatu_Data\Managed\System.dll'
    'Koikatu_Data\Managed\System.Core.dll'
    'Koikatu_Data\Managed\Assembly-CSharp.dll'
    'Koikatu_Data\Managed\Assembly-CSharp-firstpass.dll'
    'Koikatu_Data\Managed\UnityEngine.dll'
    'Koikatu_Data\Managed\UnityEngine.UI.dll'
    'BepInEx\core\BepInEx.dll'
    'BepInEx\core\0Harmony.dll'
    'BepInEx\plugins\KKAPI.dll'
    'BepInEx\plugins\CharaAnime.dll'
    'BepInEx\plugins\Console\IronPython.dll'
    'BepInEx\plugins\Console\Microsoft.Dynamic.dll'
    'BepInEx\plugins\Console\Microsoft.Scripting.dll'
    'BepInEx\plugins\Console\Microsoft.Scripting.Core.dll'
)

$required = $references
if ($CheckRuntime) {
    $required += @('Koikatu.exe')
    $required += @('Microsoft.Scripting.Metadata', 'IronPython.Modules', 'StdLib',
        'Unity.Python.Modules', 'InputSimulator', 'VNHelper', 'NLayer') |
        ForEach-Object { "BepInEx\plugins\Console\$_.dll" }
    $required += @('mmddirector.py', 'vmdlib.py', 'vmdlib_charastudio.ini',
        'vngameengine.py', 'vnsound.py', 'extplugins.py') |
        ForEach-Object { "BepInEx\plugins\Console\Lib\$_" }
}
$missing = @($required | Where-Object {
    -not (Test-Path -LiteralPath (Join-Path $GameRoot $_) -PathType Leaf)
})
if ($missing.Count) {
    throw ("Missing files under $GameRoot`n  " + ($missing -join "`n  "))
}
if ($CheckRuntime) {
    $director = Join-Path $GameRoot 'BepInEx\plugins\Console\Lib\mmddirector.py'
    $header = [string](Get-Content -LiteralPath $director -TotalCount 1 -Encoding UTF8)
    if (-not $header.Contains('MMD Director v2.9.4')) {
        throw 'Expected MMD Director v2.9.4 in the first line of mmddirector.py.'
    }
    Write-Output 'Runtime files and MMDD header OK. No game code executed.'
    return
}

$compiler = @('Framework64', 'Framework') | ForEach-Object {
    Join-Path $env:WINDIR "Microsoft.NET\$_\v4.0.30319\csc.exe"
} | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $compiler) { throw 'Cannot find the .NET Framework 4 C# compiler (csc.exe).' }

$source = Join-Path $PSScriptRoot 'src'
$files = @(Get-ChildItem -LiteralPath $source -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object { $_.FullName })
$bridge = Join-Path $source 'DirectorBridge.py'
$destination = Join-Path $PSScriptRoot 'build'
[void][IO.Directory]::CreateDirectory($destination)
$output = Join-Path $destination 'KK_FreeDance.dll'
$refs = @($references | ForEach-Object { '/reference:' + (Join-Path $GameRoot $_) })
& $compiler /nologo /noconfig /nostdlib+ /codepage:65001 /warn:4 /target:library /optimize+ `
    "/out:$output" $refs "/resource:$bridge,DirectorBridge.py" $files
if ($LASTEXITCODE -ne 0) { throw "Compilation failed (exit $LASTEXITCODE)." }
Get-Item -LiteralPath $output | Select-Object FullName, Length
