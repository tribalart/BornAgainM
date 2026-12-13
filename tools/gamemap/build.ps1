# Regenerates gamemap/ (run once per game version, Ghidra closed).
#   .\tools\gamemap\build.ps1                 -> full build
#   .\tools\gamemap\build.ps1 -Filter '^WorldObject$'   -> test on one class
param(
    [string]$Filter = '',
    [string]$DumperDir = 'C:\Users\PC1\Downloads\Il2CppDumper-master\Il2CppDumper\bin\Debug\net6.0',
    [string]$Ghidra = 'C:\Users\PC1\Downloads\ghidra_11.3.2_PUBLIC_20250415\ghidra_11.3.2_PUBLIC\support\analyzeHeadless.bat',
    [string]$ProjectDir = 'C:\Users\PC1',
    [string]$Project = 'BornAgain1'
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\..\.."
$map = Join-Path $root 'gamemap'

foreach ($d in 'types', 'code') { if (Test-Path "$map\$d") { Remove-Item "$map\$d" -Recurse -Force } }
py "$PSScriptRoot\build_types.py" "$DumperDir\dump.cs" $map
if ($LASTEXITCODE) { throw 'build_types failed' }

$gargs = @($ProjectDir, $Project, '-process', 'GameAssembly.dll', '-noanalysis', '-readOnly',
           '-scriptPath', "$root\tools\ghidra", '-postScript', 'export_code.py', $map, "$DumperDir\stringliteral.json")
if ($Filter) { $gargs += $Filter }
$ErrorActionPreference = 'Continue'
& $Ghidra @gargs 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ -match '(EXPORT|PROGRESS|ERROR|Traceback|Exception)' }
$ErrorActionPreference = 'Stop'

py "$PSScriptRoot\build_xref.py" $map
if ($LASTEXITCODE) { throw 'build_xref failed' }
