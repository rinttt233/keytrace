param(
    [int]$Steps = 600,
    [int]$Seed = 20261225,
    [int]$DelayMs = 20,
    [string]$KeytracePath = (Join-Path (Split-Path $PSScriptRoot -Parent) 'Keytrace.exe'),
    [switch]$KeepTemp
)
# 映射压测：用隔离的 Keytrace + 临时映射配置驱动小键盘方向键，检查目标窗口实际按住的键是否始终等于期望。
# 运行前请退出正在运行的 Keytrace（单实例互斥会阻止隔离实例启动）。
$ErrorActionPreference = 'Stop'
if (Get-Process Keytrace -ErrorAction SilentlyContinue) {
    throw '请先退出正在运行的 Keytrace，再运行压测脚本（脚本会临时启动隔离实例）。'
}
if (!(Test-Path $KeytracePath)) { throw "找不到 Keytrace.exe: $KeytracePath" }
$dir = Join-Path $env:TEMP ('kt-stress-' + $PID)
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $dir | Out-Null
Copy-Item $KeytracePath (Join-Path $dir 'Keytrace.exe')
$src = @'
using System; using System.IO; using System.Windows.Forms;
class T { [STAThread] static void Main(string[] a) {
 Form f=new Form(); f.Text="Keytrace Stress Target"; f.Width=420; f.Height=120; f.KeyPreview=true; string file=a[0];
 f.KeyDown += delegate(object s, KeyEventArgs e){ try { File.AppendAllText(file, "D|"+e.KeyCode+"|"+e.Modifiers+"\n"); } catch{} };
 f.KeyUp += delegate(object s, KeyEventArgs e){ try { File.AppendAllText(file, "U|"+e.KeyCode+"|"+e.Modifiers+"\n"); } catch{} };
 Application.Run(f); } }
'@
$cs = Join-Path $dir 'T.cs'
[IO.File]::WriteAllText($cs, $src, (New-Object System.Text.UTF8Encoding($false)))
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe "/out:$dir\Target.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll $cs | Out-Null
if ($LASTEXITCODE -ne 0) { throw '编译测试目标失败' }
$data = Join-Path $dir 'data'
New-Item -ItemType Directory $data | Out-Null
# 与用户当前映射一致：小键盘1/3/5 -> 左/右/上；其余方向由「小键盘方向」选项兜底
$rules = "# Keytrace mappings v2`nset`t1`t默认映射`t1`nrule2`t1`t35`t37`nrule2`t1`t34`t39`nrule2`t1`t12`t38`n"
[IO.File]::WriteAllText((Join-Path $data 'mappings.txt'), $rules, (New-Object System.Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $data 'mapping_g1.txt'), '1', (New-Object System.Text.UTF8Encoding($false)))
$log = Join-Path $dir 'target.log'
$kt = $null; $tg = $null
try {
    $kt = Start-Process -FilePath (Join-Path $dir 'Keytrace.exe') -ArgumentList '--background' -WorkingDirectory $dir -PassThru
    Start-Sleep -Seconds 2
    $tg = Start-Process -FilePath (Join-Path $dir 'Target.exe') -ArgumentList "`"$log`"" -PassThru
    for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 200; $tg.Refresh(); if ($tg.MainWindowHandle -ne [IntPtr]::Zero) { break } }
    if ($tg.MainWindowHandle -eq [IntPtr]::Zero) { throw '测试目标窗口没有出现' }
    Add-Type @'
using System; using System.Runtime.InteropServices;
public class KtStress {
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
 [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
 [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
'@
    $h = $tg.MainWindowHandle
    $fg = [KtStress]::GetForegroundWindow(); $fp = 0; $ft = [KtStress]::GetWindowThreadProcessId($fg, [ref]$fp); $cur = [KtStress]::GetCurrentThreadId()
    [KtStress]::AttachThreadInput($cur, $ft, $true) | Out-Null
    [KtStress]::BringWindowToTop($h) | Out-Null
    [KtStress]::SetForegroundWindow($h) | Out-Null
    [KtStress]::AttachThreadInput($cur, $ft, $false) | Out-Null
    Start-Sleep -Milliseconds 400
    if ([KtStress]::GetForegroundWindow() -ne $h) { throw '无法把测试目标窗口切到前台' }

    $npad = @{
        1 = @(0x61, 0x4F); 2 = @(0x62, 0x50); 3 = @(0x63, 0x51)
        4 = @(0x64, 0x4B); 5 = @(0x65, 0x4C); 6 = @(0x66, 0x4D)
        7 = @(0x67, 0x47); 8 = @(0x68, 0x48); 9 = @(0x69, 0x49)
    }
    $map = @{ 1 = 'Left'; 2 = 'Down'; 3 = 'Right'; 4 = 'Left'; 5 = 'Up'; 6 = 'Right'; 7 = 'Home'; 8 = 'Up'; 9 = 'PageUp' }
    $rng = New-Object System.Random($Seed)
    $held = New-Object 'System.Collections.Generic.HashSet[string]'
    $actual = New-Object 'System.Collections.Generic.HashSet[string]'
    $shift = $false
    $readOffset = 0; $carry = ''
    $mismatches = New-Object System.Collections.ArrayList
    $stepsDone = 0
    function Press-Key([int]$vk, [int]$scan, [bool]$up) {
        $flags = 0
        if ($up) { $flags = 2 }
        [KtStress]::keybd_event([byte]$vk, [byte]$scan, [uint32]$flags, [UIntPtr]::Zero)
    }
    function Consume-Log {
        $script:readOffset = $script:readOffset
        if (!(Test-Path $log)) { return }
        $fs = New-Object IO.FileStream($log, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try {
            if ($fs.Length -le $script:readOffset) { return }
            $buf = New-Object byte[] ($fs.Length - $script:readOffset)
            [void]$fs.Seek($script:readOffset, [IO.SeekOrigin]::Begin)
            [void]$fs.Read($buf, 0, $buf.Length)
            $script:readOffset = $fs.Length
            $text = $script:carry + [Text.Encoding]::UTF8.GetString($buf)
            $lines = $text -split "`n"
            $script:carry = $lines[$lines.Count - 1]
            for ($i = 0; $i -lt $lines.Count - 1; $i++) {
                $parts = $lines[$i].Trim() -split '\|'
                if ($parts.Count -lt 2) { continue }
                if ($parts[0] -eq 'D') { [void]$actual.Add($parts[1]) }
                elseif ($parts[0] -eq 'U') { [void]$actual.Remove($parts[1]) }
            }
        } finally { $fs.Dispose() }
    }
    function Get-Expected {
        $exp = New-Object 'System.Collections.Generic.HashSet[string]'
        if ($script:shift) { [void]$exp.Add('ShiftKey') }
        foreach ($k in $script:held) { [void]$exp.Add($map[[int]$k]) }
        return $exp
    }
    for ($step = 1; $step -le $Steps; $step++) {
        $roll = $rng.Next(100)
        $action = ''
        if ($roll -lt 16) {
            if (!$shift) { Press-Key 0xA0 0x2A $false; $shift = $true; $action = 'Shift-down' }
            elseif ($held.Count -gt 0) { $key = @($held)[$rng.Next($held.Count)]; Press-Key $npad[[int]$key][0] $npad[[int]$key][1] $false; $action = "repeat N$key" }
            else { Press-Key 0xA0 0x2A $true; $shift = $false; $action = 'Shift-up' }
        } elseif ($roll -lt 32) {
            if ($shift) { Press-Key 0xA0 0x2A $true; $shift = $false; $action = 'Shift-up' }
            elseif ($held.Count -lt 4) { $key = $rng.Next(1, 10); if ($held.Add([string]$key)) { Press-Key $npad[$key][0] $npad[$key][1] $false; $action = "N$key-down" } }
        } elseif ($roll -lt 76) {
            $cand = @(1..9 | Where-Object { !$held.Contains([string]$_) })
            if ($cand.Count -gt 0 -and $held.Count -lt 4) { $key = $cand[$rng.Next($cand.Count)]; [void]$held.Add([string]$key); Press-Key $npad[$key][0] $npad[$key][1] $false; $action = "N$key-down" }
        } elseif ($roll -lt 93 -and $held.Count -gt 0) {
            $key = @($held)[$rng.Next($held.Count)]; [void]$held.Remove([string]$key); Press-Key $npad[[int]$key][0] $npad[[int]$key][1] $true; $action = "N$key-up"
        } elseif ($held.Count -gt 0) {
            $key = @($held)[$rng.Next($held.Count)]; Press-Key $npad[[int]$key][0] $npad[[int]$key][1] $false; $action = "repeat N$key"
        }
        $stepsDone = $step
        Start-Sleep -Milliseconds $DelayMs
        Consume-Log
        $exp = Get-Expected
        $missing = @($exp | Where-Object { !$actual.Contains($_) })
        $extra = @($actual | Where-Object { !$exp.Contains($_) })
        if ($missing.Count -gt 0 -or $extra.Count -gt 0) {
            [void]$mismatches.Add([pscustomobject]@{ Step = $step; Action = $action; Shift = $shift; Physical = (@($held) -join ','); Expected = (@($exp | Sort-Object) -join ','); Actual = (@($actual | Sort-Object) -join ','); Missing = ($missing -join ','); Extra = ($extra -join ',') })
            if ($mismatches.Count -le 10) { Write-Host "MISMATCH step $step action=$action physical=$(@($held) -join ',') shift=$shift expected=$(@($exp|Sort-Object) -join ',') actual=$(@($actual|Sort-Object) -join ',')" }
        }
    }
    # 全部松开并检查能回到空状态
    foreach ($k in @($held)) { Press-Key $npad[[int]$k][0] $npad[[int]$k][1] $true }
    if ($shift) { Press-Key 0xA0 0x2A $true }
    $held.Clear(); $shift = $false
    Start-Sleep -Milliseconds 400
    Consume-Log
    $leftover = @($actual)
    Write-Host ("压测完成: steps={0}, mismatches={1}, leftover=[{2}], temp={3}" -f $stepsDone, $mismatches.Count, ($leftover -join ','), $dir)
    if ($mismatches.Count -gt 0) {
        $mismatchFile = Join-Path $dir 'mismatches.txt'
        $mismatches | Format-Table -AutoSize | Out-String -Width 240 | Set-Content $mismatchFile -Encoding UTF8
        Write-Host "mismatch details: $mismatchFile"
        exit 2
    }
    if ($leftover.Count -gt 0) { exit 3 }
} finally {
    if ($tg -and !$tg.HasExited) { Stop-Process -Id $tg.Id -Force -ErrorAction SilentlyContinue }
    if ($kt -and !$kt.HasExited) { Stop-Process -Id $kt.Id -Force -ErrorAction SilentlyContinue }
    if (!$KeepTemp -and (Test-Path $dir)) { Start-Sleep -Milliseconds 300; Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue }
}
