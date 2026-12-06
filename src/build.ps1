# 一键构建：生成图标 -> 编译 exe -> 填充到 2 MB（输出到上级目录）
# 必须用 PowerShell 7（pwsh）运行：powershell -File 旧版会把中文路径读成乱码
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$root = Split-Path -Parent $src
$exe = Join-Path $root 'GitHub直达.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

& (Join-Path $src 'Make-Icon.ps1')

& $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" `
    "/win32icon:$src\icon.ico" "/win32manifest:$src\app.manifest" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    "$src\Program.cs" "$src\Updater.cs"

if (-not (Test-Path -LiteralPath $exe)) {
    throw "编译失败，未生成 $exe"
}

# 填充到 2 MB：追加在 PE 尾部的数据不影响运行，只是让体积看起来正常些
$target = 2 * 1024 * 1024
$size = (Get-Item -LiteralPath $exe).Length
if ($size -lt $target) {
    $pad = $target - $size
    $fs = [System.IO.File]::Open($exe, [System.IO.FileMode]::Append, [System.IO.FileAccess]::Write)
    try {
        $fs.Write((New-Object 'byte[]' $pad), 0, $pad)
    }
    finally {
        $fs.Close()
    }
}

$final = (Get-Item -LiteralPath $exe).Length
"built: $exe ($final bytes)"