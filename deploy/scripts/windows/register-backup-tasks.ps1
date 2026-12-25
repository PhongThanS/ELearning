# Đăng ký lịch sao lưu trên máy Windows chạy Docker Desktop (thay cho cron của Linux, docs/09-van-hanh.md mục 6).
# Gỡ ba task của bản SQL Server cũ (Backup full / diff / log) rồi tạo một task chạy backup.sh mỗi 15 phút.
# Task chạy dưới tài khoản người dùng hiện tại khi đã đăng nhập (Docker Desktop cũng chạy trong phiên đăng nhập),
# chạy bù nếu lỡ lịch, ẩn cửa sổ. Log: backups\backup.log.
#   powershell -ExecutionPolicy Bypass -File deploy\scripts\windows\register-backup-tasks.ps1 [-IntervalMinutes 5]
# Chỉ gỡ, không tạo task mới (máy dev không cần sao lưu):
#   powershell -ExecutionPolicy Bypass -File deploy\scripts\windows\register-backup-tasks.ps1 -RemoveOnly
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path,
    [ValidateRange(5, 1440)][int]$IntervalMinutes = 15,
    [switch]$RemoveOnly
)

$ErrorActionPreference = 'Stop'
$taskPath = '\ELearning\'

foreach ($name in 'Backup full', 'Backup diff', 'Backup log', 'Backup') {
    $task = Get-ScheduledTask -TaskPath $taskPath -TaskName $name -ErrorAction SilentlyContinue
    if ($task) {
        $task | Unregister-ScheduledTask -Confirm:$false
        Write-Host "Đã gỡ $taskPath$name"
    }
}
if ($RemoveOnly) { return }

$vbs = Join-Path $PSScriptRoot 'run-backup.vbs'
$action = New-ScheduledTaskAction -Execute 'wscript.exe' -Argument "`"$vbs`"" -WorkingDirectory $Root
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date).Date `
    -RepetitionInterval (New-TimeSpan -Minutes $IntervalMinutes) -RepetitionDuration (New-TimeSpan -Days 3650)
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit (New-TimeSpan -Minutes 30) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskPath $taskPath -TaskName 'Backup' -Action $action -Trigger $trigger -Settings $settings `
    -Description "ELearning: sao lưu PostgreSQL và ảnh mỗi $IntervalMinutes phút (docs/09-van-hanh.md mục 6)" | Out-Null
Write-Host "Đã đăng ký ${taskPath}Backup, chạy mỗi $IntervalMinutes phút"

Get-ScheduledTask -TaskPath $taskPath | Get-ScheduledTaskInfo |
    Select-Object TaskName, NextRunTime | Format-Table -AutoSize
