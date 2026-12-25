' Chạy deploy/scripts/backup.sh bằng Git Bash, ẩn cửa sổ (Task Scheduler trên Windows không có cron).
'   wscript.exe run-backup.vbs
' Thư mục làm việc của task phải là thư mục gốc repo (register-backup-tasks.ps1 đặt sẵn).
' Kết quả ghi vào backups\backup.log; mã thoát của backup.sh được trả về cho lịch sử task.
Option Explicit

Dim shell, bash, exitCode
Set shell = CreateObject("WScript.Shell")

' Ba task của bản SQL Server cũ gọi kèm full / diff / log: không làm gì, trả mã 2 cho lịch sử task
If WScript.Arguments.Count <> 0 Then
    WScript.Quit 2
End If

' Đường dẫn Git Bash lấy từ registry của Git for Windows, không có thì dùng vị trí mặc định
On Error Resume Next
bash = shell.RegRead("HKLM\SOFTWARE\GitForWindows\InstallPath") & "\bin\bash.exe"
If Err.Number <> 0 Then bash = "C:\Program Files\Git\bin\bash.exe"
On Error GoTo 0

exitCode = shell.Run("""" & bash & """ -c ""mkdir -p backups && deploy/scripts/backup.sh >> backups/backup.log 2>&1""", 0, True)
WScript.Quit exitCode
