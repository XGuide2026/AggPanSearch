$ErrorActionPreference = "Continue"
$base = "http://localhost:5000/admin"
$session = $null

$img = Invoke-WebRequest -Uri "$base/Home/GetCaptchaImage?t=5" -SessionVariable session -TimeoutSec 20 -UseBasicParsing
Write-Output ("captcha status: " + $img.StatusCode + " bytes=" + $img.RawContentLength)

$found = -1
for ($a = 0; $a -le 81; $a++) {
    $fields = @{ "userName"="admin"; "password"="probe"; "captchaCode"="$a" }
    $r = Invoke-WebRequest -Uri "$base/Home/LoginJson" -Method Post -Body $fields -WebSession $session -TimeoutSec 20 -UseBasicParsing
    $body = $r.Content
    $capErr = [string]([char]0x9A8C + [char]0x8BC1 + [char]0x7801)
    if ($body -notmatch $capErr) {
        Write-Output ("candidate answer: " + $a)
        Write-Output ("resp: " + $body)
        $found = $a
        break
    }
}
if ($found -lt 0) {
    Write-Output "NO ANSWER FOUND"
    exit 1
}

foreach ($pwd in @("123456","Admin@123","admin123","AggPanSearch")) {
    $fields = @{ "userName"="admin"; "password"=$pwd; "captchaCode"="$found" }
    $r = Invoke-WebRequest -Uri "$base/Home/LoginJson" -Method Post -Body $fields -WebSession $session -TimeoutSec 20 -UseBasicParsing
    Write-Output ("pwd [" + $pwd + "] => " + $r.Content)
}