<#
  Cập nhật SClass trên máy chủ Windows bằng một lệnh (deploy/server/README.md mục 5).
  Đặt file này cạnh docker-compose.yml và .env (ví dụ C:\elearning), rồi chạy:
      powershell -ExecutionPolicy Bypass -File C:\elearning\update.ps1
  hoặc bấm đúp update.cmd.

  Các bước: bật Docker nếu đang tắt -> hỏi GitHub commit mới nhất của nhánh main và chờ GitHub Actions build xong
  -> sao lưu database -> tải docker-compose.yml mới nhất -> kéo image mới -> khởi động lại (database tự cập nhật qua
  "migrate") -> kiểm tra web / API và đúng phiên bản -> dọn image cũ -> tự cập nhật script.
  Code mới chỉ cần được đẩy lên nhánh main (từ bất kỳ máy nào); máy chủ không cần mã nguồn.
  Không đụng tới .env (mật khẩu, token) và dữ liệu. Có bước nào lỗi thì dừng và báo, không làm tiếp.

  Tham số:
    -SkipBackup   bỏ qua sao lưu database (không khuyến nghị)
    -KeepCompose  giữ nguyên docker-compose.yml đang có, không tải bản mới
    -NoWait       không chờ GitHub build xong bản mới nhất, lấy ngay bản đã build gần nhất
#>
param(
    [switch]$SkipBackup,
    [switch]$KeepCompose,
    [switch]$NoWait
)

# Không dùng "Stop": PowerShell 5.1 coi mọi dòng docker ghi ra stderr (tiến trình pull…) là lỗi.
# Lỗi được kiểm tra tường minh qua $LASTEXITCODE (lệnh docker) và try/catch (-ErrorAction Stop).
$ErrorActionPreference = "Continue"
$Repo = "https://raw.githubusercontent.com/PhongThanS/ELearning/main/deploy/server"
$Api = "https://api.github.com/repos/PhongThanS/ELearning"
# Windows PowerShell 5.1 có thể mặc định TLS cũ; GitHub yêu cầu TLS 1.2
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$Dir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $Dir

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
New-Item -ItemType Directory -Force (Join-Path $Dir "logs") | Out-Null
Start-Transcript -Path (Join-Path $Dir "logs\update-$stamp.log") | Out-Null

# Font mặc định của cửa sổ cmd trên Windows Server / Windows 10 không có chữ tiếng Việt có dấu (hiện thành "?"):
# mọi thông báo của script được in không dấu để đọc được trên mọi máy.
function Plain([string]$text) {
    $decomposed = $text.Replace("đ", "d").Replace("Đ", "D").Normalize([Text.NormalizationForm]::FormD)
    $sb = New-Object Text.StringBuilder
    foreach ($ch in $decomposed.ToCharArray()) {
        if ([Globalization.CharUnicodeInfo]::GetUnicodeCategory($ch) -ne [Globalization.UnicodeCategory]::NonSpacingMark) { [void]$sb.Append($ch) }
    }
    return $sb.ToString().Replace("—", "-").Replace("…", "...")
}
function Say([string]$text, [string]$color = "Gray") { Write-Host (Plain $text) -ForegroundColor $color }
function Step($text) { Write-Host ""; Say "==> $text" Cyan }
function Ok($text) { Say "    [OK] $text" Green }
function Warn($text) { Say "    [!] $text" Yellow }
function Fail($text) {
    Write-Host ""
    Say "[LỖI] $text" Red
    Say "Nhật ký: $Dir\logs\update-$stamp.log"
    Stop-Transcript | Out-Null
    exit 1
}

# "docker info" có thể treo khi Docker Desktop đang khởi động dở: chạy có giới hạn thời gian
function DockerReady([int]$timeoutSeconds = 15) {
    # Dùng System.Diagnostics.Process: Start-Process -PassThru của PowerShell 5.1 trả ExitCode rỗng
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo "docker", "info --format {{.ServerVersion}}"
        $psi.UseShellExecute = $false
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.CreateNoWindow = $true
        $proc = [System.Diagnostics.Process]::Start($psi)
        if (-not $proc.WaitForExit($timeoutSeconds * 1000)) {
            try { $proc.Kill() } catch { }
            return $false
        }
        return $proc.ExitCode -eq 0
    } catch {
        return $false
    }
}

# Gọi lệnh ngoài (docker…), dừng nếu mã thoát khác 0
function Run([string]$what, [scriptblock]$cmd) {
    & $cmd
    if ($LASTEXITCODE -ne 0) { Fail "$what (mã lỗi $LASTEXITCODE)" }
}

# Đọc giá trị trong .env (bỏ dòng chú thích); trả $default nếu không có
function EnvValue([string]$name, [string]$default) {
    $line = Get-Content (Join-Path $Dir ".env") -Encoding UTF8 |
        Where-Object { $_ -match "^\s*$name\s*=" } | Select-Object -Last 1
    if (-not $line) { return $default }
    $value = ($line -split "=", 2)[1].Trim().Trim('"')
    if ([string]::IsNullOrWhiteSpace($value)) { return $default }
    return $value
}

# Trả về lý do TUNNEL_IP sai, hoặc $null nếu dùng được. Khi có dịch vụ "tunnel", đây còn là địa chỉ Docker cấp cho nó:
# sai kiểu, ngoài DOCKER_SUBNET hoặc trùng gateway thì "docker compose up" dừng giữa chừng và trang ngừng chạy.
function Get-TunnelIpError([string]$ip, [string]$subnet, [bool]$tunnelService) {
    if (-not $ip) { return $null }
    $octet = "(25[0-5]|2[0-4][0-9]|1[0-9][0-9]|[1-9]?[0-9])"
    if ($ip -notmatch "^$octet\.$octet\.$octet\.$octet$") {
        return "chỉ điền một địa chỉ IPv4, không kèm cổng, http://, dấu <> hay dải mạng"
    }
    if (-not $tunnelService -or $subnet -notmatch "^$octet\.$octet\.$octet\.$octet/([0-9]|[12][0-9]|3[0-2])$") { return $null }
    $toNumber = { param($a) $n = [long]0; foreach ($part in $a.Split(".")) { $n = $n * 256 + [long]$part }; $n }
    $base, $bits = $subnet -split "/"
    $size = [long][Math]::Pow(2, 32 - [int]$bits)
    $first = & $toNumber $base
    $first -= $first % $size
    $offset = (& $toNumber $ip) - $first
    if ($offset -lt 0 -or $offset -ge $size) { return "phải nằm trong DOCKER_SUBNET ($subnet)" }
    if ($offset -le 1 -or $offset -eq $size - 1) { return "địa chỉ này Docker đã dùng (gateway, đầu hoặc cuối dải); chọn một địa chỉ khác gần cuối dải $subnet" }
    return $null
}

Say "Cập nhật SClass — $Dir — $(Get-Date -Format 'dd/MM/yyyy HH:mm')" White

# ---------------------------------------------------------------- 0. Kiểm tra thư mục
Step "Kiểm tra thư mục cài đặt"
if (-not (Test-Path (Join-Path $Dir ".env"))) { Fail "Không thấy file .env trong $Dir. Đặt update.ps1 cạnh .env và docker-compose.yml." }
if (-not (Test-Path (Join-Path $Dir "docker-compose.yml"))) { Fail "Không thấy docker-compose.yml trong $Dir." }
$tunnelIp = ((EnvValue "TUNNEL_IP" "") -replace '(^|\s+)#.*$', '').Trim().Trim('"', "'")
$tunnelIpError = Get-TunnelIpError $tunnelIp (EnvValue "DOCKER_SUBNET" "172.28.0.0/24") ((EnvValue "COMPOSE_PROFILES" "") -match "tunnel")
if ($tunnelIpError) { Fail "TUNNEL_IP=$tunnelIp trong .env không hợp lệ: $tunnelIpError (README mục 6). Chưa thay đổi gì, bản cũ vẫn chạy." }
Ok "Có .env và docker-compose.yml"

# ---------------------------------------------------------------- 1. Docker
Step "Kiểm tra Docker"
if (-not (DockerReady)) {
    if (-not (Get-Process "Docker Desktop" -ErrorAction SilentlyContinue)) {
        $desktop = Join-Path $env:ProgramFiles "Docker\Docker\Docker Desktop.exe"
        if (-not (Test-Path $desktop)) { Fail "Docker chưa chạy và không tìm thấy Docker Desktop." }
        Warn "Docker đang tắt, đang bật Docker Desktop…"
        Start-Process $desktop
    } else {
        Warn "Docker Desktop đang khởi động…"
    }
    Write-Host -NoNewline (Plain "    Đang chờ Docker (tối đa 5 phút) ")
    $ready = $false
    $deadline = (Get-Date).AddMinutes(5)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 5
        Write-Host -NoNewline "."
        if (DockerReady) { $ready = $true; break }
    }
    Write-Host ""
    if (-not $ready) { Fail "Docker chưa sẵn sàng sau 5 phút. Mở Docker Desktop, chờ biểu tượng cá voi chuyển xanh rồi chạy lại." }
}
Ok "Docker đang chạy"

# ---------------------------------------------------------------- 1b. Bản mới nhất trên nhánh main
# Mỗi lần code được đẩy lên main, GitHub Actions (workflow "release") build image :latest. Commit chỉ sửa tài liệu
# không build lại, khi đó bản build gần nhất vẫn là bản mới nhất. API GitHub không cần đăng nhập (60 lần gọi / giờ).
Step "Kiểm tra bản mới nhất trên GitHub (nhánh main)"
$expected = $null
try {
    $head = Invoke-RestMethod "$Api/commits/main" -TimeoutSec 20 -ErrorAction Stop
    Ok ("Commit mới nhất: {0} — {1}" -f $head.sha.Substring(0, 7), ($head.commit.message -split "`n")[0])
    $deadline = (Get-Date).AddMinutes(30)
    $printed = $false
    while ($true) {
        $runs = (Invoke-RestMethod "$Api/actions/workflows/release.yml/runs?branch=main&per_page=10" -TimeoutSec 20 -ErrorAction Stop).workflow_runs
        $pending = @($runs | Where-Object { $_.status -ne "completed" })
        if ($pending.Count -eq 0 -or $NoWait -or (Get-Date) -gt $deadline) { break }
        if (-not $printed) {
            Write-Host -NoNewline (Plain "    GitHub đang build bản $($pending[0].head_sha.Substring(0, 7)), đang chờ (tối đa 30 phút) ")
            $printed = $true
        }
        Write-Host -NoNewline "."
        Start-Sleep -Seconds 45
    }
    if ($printed) { Write-Host "" }
    if (@($runs | Where-Object { $_.status -ne "completed" }).Count -gt 0) {
        Warn "GitHub vẫn đang build — triển khai bản đã build gần nhất (chạy lại sau ít phút để lấy bản mới hơn)"
    }
    $headRun = $runs | Where-Object { $_.head_sha -eq $head.sha } | Select-Object -First 1
    if ($headRun -and $headRun.status -eq "completed" -and $headRun.conclusion -ne "success") {
        Warn "Bản mới nhất build LỖI trên GitHub — triển khai bản build thành công gần nhất. Xem tab Actions trên GitHub."
    }
    $lastOk = $runs | Where-Object { $_.status -eq "completed" -and $_.conclusion -eq "success" } | Select-Object -First 1
    if ($lastOk) {
        $expected = $lastOk.head_sha
        if (-not $headRun) { Ok "Commit mới nhất không đổi code chạy trên máy chủ (chỉ tài liệu…) — dùng bản build gần nhất" }
        Ok ("Sẽ triển khai bản {0}" -f $expected.Substring(0, 7))
    }
} catch {
    Warn "Không hỏi được GitHub ($($_.Exception.Message)) — vẫn lấy image mới nhất đã build"
}

# ---------------------------------------------------------------- 2. Sao lưu database
$dbUser = EnvValue "POSTGRES_USER" "postgres"
$dbName = EnvValue "DB_NAME" "elearning_db"
$backupDir = EnvValue "BACKUP_DIR" "./backups"
if ($SkipBackup) {
    Step "Sao lưu database"
    Warn "Bỏ qua theo tham số -SkipBackup"
} else {
    Step "Sao lưu database trước khi cập nhật"
    $running = docker compose ps --status running --services 2>$null
    if ($running -contains "postgres") {
        $file = "before-update-$stamp.dump"
        # Thư mục BACKUP_DIR của máy chủ được gắn vào /backups trong container postgres
        Run "Sao lưu database" { docker compose exec -T postgres pg_dump -U $dbUser -d $dbName -Fc -f "/backups/$file" }
        $hostDir = [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($backupDir)) { $backupDir } else { Join-Path $Dir $backupDir }))
        $saved = Join-Path $hostDir $file
        if (Test-Path $saved) {
            Ok ("Đã sao lưu: {0} ({1:N1} MB)" -f $saved, ((Get-Item $saved).Length / 1MB))
            # Giữ 10 bản sao lưu trước-cập-nhật gần nhất
            Get-ChildItem $hostDir -Filter "before-update-*.dump" | Sort-Object LastWriteTime -Descending |
                Select-Object -Skip 10 | Remove-Item -Force
        } else {
            Warn "Lệnh sao lưu chạy xong nhưng không thấy file $saved — kiểm tra BACKUP_DIR trong .env"
        }
    } else {
        Warn "Database chưa chạy (lần cài đầu?) — bỏ qua sao lưu"
    }
}

# ---------------------------------------------------------------- 3. docker-compose.yml mới nhất
Step "Tải cấu hình docker-compose.yml mới nhất"
if ($KeepCompose) {
    Warn "Giữ nguyên docker-compose.yml theo tham số -KeepCompose"
} else {
    $current = Join-Path $Dir "docker-compose.yml"
    $incoming = Join-Path $Dir "docker-compose.yml.new"
    try {
        Invoke-WebRequest "$Repo/docker-compose.yml" -OutFile $incoming -UseBasicParsing -ErrorAction Stop
    } catch {
        Fail "Không tải được docker-compose.yml từ GitHub: $($_.Exception.Message)"
    }
    if ((Get-FileHash $incoming).Hash -eq (Get-FileHash $current).Hash) {
        Remove-Item $incoming
        Ok "Không đổi"
    } else {
        docker compose -f $incoming config --quiet 2>$null
        if ($LASTEXITCODE -ne 0) {
            Remove-Item $incoming
            Fail "docker-compose.yml mới không hợp lệ với .env hiện tại — giữ bản cũ. Chạy lại với -KeepCompose để cập nhật image."
        }
        Copy-Item $current "$current.bak-$stamp" -ErrorAction Stop
        Move-Item $incoming $current -Force -ErrorAction Stop
        Ok "Đã cập nhật (bản cũ: docker-compose.yml.bak-$stamp)"
    }
}

# ---------------------------------------------------------------- 4. Image mới + khởi động lại
Step "Tải image mới (có thể mất vài phút)"
Run "Tải image" { docker compose pull --quiet }
Ok "Đã tải xong"

Step "Khởi động lại (database tự cập nhật trước khi API chạy)"
Run "Khởi động" { docker compose up -d --remove-orphans }

# migrate / seed chạy một lần rồi thoát: phải thoát với mã 0
foreach ($svc in "migrate", "seed") {
    $exit = $null
    for ($i = 0; $i -lt 60; $i++) {
        $status = docker compose ps -a --format "{{.Service}}|{{.State}}|{{.ExitCode}}" 2>$null |
            Where-Object { $_ -like "$svc|*" } | Select-Object -First 1
        if ($status) {
            $parts = $status -split "\|"
            if ($parts[1] -eq "exited") { $exit = [int]$parts[2]; break }
        }
        Start-Sleep -Seconds 2
    }
    if ($null -eq $exit) { Fail "$svc chưa chạy xong sau 2 phút. Xem: docker compose logs $svc" }
    if ($exit -ne 0) { Fail "$svc lỗi (mã $exit). Xem: docker compose logs $svc --tail 50" }
    Ok "$svc xong"
}

# ---------------------------------------------------------------- 5. Kiểm tra
Step "Kiểm tra web và API"
$port = EnvValue "HTTP_PORT" "8080"
# Nginx tự phục vụ HTTPS: cổng 80 chỉ chuyển hướng, và chứng chỉ cấp cho tên miền chứ không cho localhost nên phải bỏ qua bước kiểm chứng chỉ
$https = (EnvValue "COMPOSE_FILE" "") -match "docker-compose\.https\.yml"
$local = if ($https) { "https://localhost" } elseif ($port -eq "80") { "http://localhost" } else { "http://localhost:$port" }
function Get-LocalStatus([string]$path, [int]$timeoutSec) {
    if (-not $https) { return (Invoke-WebRequest "$local$path" -UseBasicParsing -TimeoutSec $timeoutSec -ErrorAction Stop).StatusCode }
    $code = curl.exe -sk -o NUL -w "%{http_code}" --max-time $timeoutSec "$local$path"
    if ($code -ne "200") { throw "HTTP $code" }
    return [int]$code
}
$healthy = $false
for ($i = 0; $i -lt 40; $i++) {
    try {
        if ((Get-LocalStatus "/health/ready" 5) -eq 200) { $healthy = $true; break }
    } catch { }
    Start-Sleep -Seconds 3
}
if (-not $healthy) { Fail "API chưa sẵn sàng sau 2 phút ($local/health/ready). Xem: docker compose logs web api --tail 50" }
Ok "API sẵn sàng"
try {
    Ok "Web trả về $(Get-LocalStatus "/" 10)"
} catch { Fail "Web không trả lời tại $local/ : $($_.Exception.Message)" }

if (-not (EnvValue "DB_APP_USER" "")) {
    Warn "Chưa đặt DB_APP_USER và DB_APP_PASSWORD trong .env: API đang dùng tài khoản quản trị của PostgreSQL (README mục 3)"
}

# Container web cảnh báo khi TUNNEL_IP viết sai hoặc không có tác dụng (chỉ tìm chữ ASCII, tránh lệch bảng mã)
$tunnelWarning = docker compose logs web --no-log-prefix 2>$null | Where-Object { $_ -match '^[^"]*TUNNEL_IP' } | Select-Object -Last 1
if ($tunnelWarning) { Warn $tunnelWarning }

$services = docker compose ps --services --status running 2>$null
if ((EnvValue "COMPOSE_PROFILES" "") -match "tunnel") {
    if ($services -contains "tunnel") { Ok "Cloudflare Tunnel đang chạy" } else { Warn "Cloudflare Tunnel KHÔNG chạy — xem: docker compose logs tunnel --tail 20" }
    if (-not (EnvValue "TUNNEL_IP" "")) { Warn "Chưa đặt TUNNEL_IP trong .env: mọi khách qua tunnel bị tính chung một IP (README mục 6)" }
}

# Lấy nhãn dạng JSON rồi đọc trong PowerShell: PowerShell 5.1 làm hỏng dấu " khi truyền --format cho docker
$labels = docker image inspect "$(EnvValue 'IMAGE_REGISTRY' 'ghcr.io/phongthans')/elearning-api:$(EnvValue 'IMAGE_TAG' 'latest')" --format "{{json .Config.Labels}}" 2>$null
if ($LASTEXITCODE -eq 0 -and $labels) {
    $revision = ($labels | ConvertFrom-Json)."org.opencontainers.image.revision"
    if ($revision) {
        $short = $revision.Substring(0, [Math]::Min(7, $revision.Length))
        if (-not $expected) { Ok "Phiên bản: $short" }
        elseif ($revision -eq $expected) { Ok "Phiên bản: $short — đúng bản mới nhất trên main" }
        else { Warn ("Phiên bản đang chạy {0} khác bản mong đợi {1} — chạy lại script sau ít phút" -f $short, $expected.Substring(0, 7)) }
    }
}

# ---------------------------------------------------------------- 6. Dọn dẹp + tự cập nhật script
Step "Dọn image cũ không còn dùng"
docker image prune -f 2>$null | Out-Null
Ok "Xong"

try {
    $selfNew = Join-Path $Dir "update.ps1.new"
    Invoke-WebRequest "$Repo/update.ps1" -OutFile $selfNew -UseBasicParsing -ErrorAction Stop
    if ((Get-FileHash $selfNew).Hash -ne (Get-FileHash $MyInvocation.MyCommand.Path).Hash) {
        Move-Item $selfNew $MyInvocation.MyCommand.Path -Force
        Ok "Script update.ps1 đã được cập nhật cho lần chạy sau"
    } else {
        Remove-Item $selfNew
    }
} catch {
    Warn "Không tải được bản mới của update.ps1 (không ảnh hưởng lần cập nhật này)"
}

Write-Host ""
Say "HOÀN TẤT. Web: $(EnvValue 'PUBLIC_ORIGIN' $local)" Green
Say "Người dùng đang mở web: nhấn Ctrl+F5 nếu giao diện chưa đổi."
Stop-Transcript | Out-Null
