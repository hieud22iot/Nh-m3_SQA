$ErrorActionPreference = 'Stop'
$BaseUrl = if ($env:BASE_URL) { $env:BASE_URL.TrimEnd('/') } else { 'http://localhost:8081/api' }

function Wait-Endpoint([string]$Url, [int]$Seconds = 120) {
  $deadline = (Get-Date).AddSeconds($Seconds)
  do {
    try {
      $response = Invoke-WebRequest -UseBasicParsing -Uri $Url -TimeoutSec 5
      if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 500) { return }
    } catch { Start-Sleep -Seconds 2 }
  } while ((Get-Date) -lt $deadline)
  throw "Timeout waiting for $Url"
}

Write-Host '[1/5] Waiting for gateway...'
Wait-Endpoint 'http://localhost:8081/health'

Write-Host '[2/5] Checking auth config...'
$config = Invoke-RestMethod "$BaseUrl/auth/config"
if (-not $config.phoneOtpEnabled) { throw 'Phone OTP is not enabled.' }

Write-Host '[3/5] Logging in seeded accounts...'
$admin = Invoke-RestMethod -Method Post -Uri "$BaseUrl/auth/login" -ContentType 'application/json' -Body (@{ email='admin@bienso.vn'; password='Admin@123456' } | ConvertTo-Json)
$bidder = Invoke-RestMethod -Method Post -Uri "$BaseUrl/auth/login" -ContentType 'application/json' -Body (@{ email='bidder1@bienso.vn'; password='Bidder@123456' } | ConvertTo-Json)
if (-not $admin.accessToken -or -not $bidder.accessToken) { throw 'Seed login failed.' }

Write-Host '[4/5] Checking public and protected APIs...'
$auctions = Invoke-RestMethod "$BaseUrl/auctions"
$dashboard = Invoke-RestMethod "$BaseUrl/reports/dashboard"
$users = Invoke-RestMethod "$BaseUrl/auth/admin/users" -Headers @{ Authorization = "Bearer $($admin.accessToken)" }
$payments = Invoke-RestMethod "$BaseUrl/payments/me" -Headers @{ Authorization = "Bearer $($bidder.accessToken)" }
if ($null -eq $auctions -or $null -eq $dashboard -or $null -eq $users -or $null -eq $payments) { throw 'API response missing.' }

Write-Host '[5/5] Checking service health endpoints...'
foreach ($service in @('auth','auction','bidding','payment','notification','report')) {
  $response = Invoke-WebRequest -UseBasicParsing -Uri "$BaseUrl/health/$service" -TimeoutSec 10
  if ($response.StatusCode -ne 200) { throw "$service health failed." }
}

Write-Host 'SMOKE TEST PASSED' -ForegroundColor Green
