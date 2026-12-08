# 台历 构建脚本：仅依赖 Windows 自带的 .NET Framework 4.x 编译器 (csc.exe)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw '未找到 .NET Framework 4 编译器 csc.exe' }

$dist = Join-Path $root 'dist'
$obj = Join-Path $root 'obj'
New-Item -ItemType Directory -Force $dist, $obj | Out-Null
$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$refs = '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
# x86 + 非并发 GC：内存占用最低
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:x86', '/utf8output', '/codepage:65001') + $refs

# 第一步：编译临时程序生成图标
$tmpExe = Join-Path $obj 'iconmaker.exe'
& $csc @common "/out:$tmpExe" @src
if ($LASTEXITCODE -ne 0) { throw '编译失败' }
$ico = Join-Path $obj 'taili.ico'
Start-Process -FilePath $tmpExe -ArgumentList '/makeicon', "`"$ico`"" -Wait -NoNewWindow

# 第二步：带图标正式编译
$out = Join-Path $dist 'Taili.exe'
$iconArg = @()
if (Test-Path $ico) { $iconArg = @("/win32icon:$ico") }
& $csc @common "/out:$out" @iconArg @src
if ($LASTEXITCODE -ne 0) { throw '编译失败' }

@'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.0"/></startup>
  <runtime><gcConcurrent enabled="false"/></runtime>
</configuration>
'@ | Set-Content -Encoding UTF8 (Join-Path $dist 'Taili.exe.config')

Write-Host "构建完成: $out" -ForegroundColor Green
