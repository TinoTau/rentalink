# Memory monitor: logs Windows memory usage every minute to memwatch\log.csv.
# When used memory reaches 90% it also saves a full process snapshot to memwatch\snapshots\.
# Uses WMI performance classes (works on Chinese Windows, unlike Get-Counter paths).
# Stop with Ctrl+C or by closing the window.

$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$log = Join-Path $dir 'log.csv'
$snapDir = Join-Path $dir 'snapshots'
New-Item -ItemType Directory -Force -Path $snapDir | Out-Null
$intervalSeconds = 60
$alertPercent = 90
$lastSnapshot = [datetime]::MinValue

if (-not (Test-Path $log)) {
  'time,totalMB,availableMB,usedPct,committedMB,commitLimitMB,cacheMB,nonpagedPoolMB,pagedPoolMB,modifiedMB,processWorkingSetSumMB,processPrivateSumMB,unaccountedMB,top5WorkingSet,top5Private' |
    Out-File -FilePath $log -Encoding utf8
}

function MB($bytes) { [math]::Round($bytes / 1MB) }

Write-Host "Memory monitor started. Logging every $intervalSeconds s to $log"
Write-Host 'Leave this window open (it can be minimised). Close it to stop.'

while ($true) {
  try {
    $os = Get-CimInstance Win32_OperatingSystem
    $mem = Get-CimInstance Win32_PerfFormattedData_PerfOS_Memory
    $procs = Get-Process

    $totalMB = [math]::Round($os.TotalVisibleMemorySize / 1KB)
    $availMB = [math]::Round($os.FreePhysicalMemory / 1KB)
    $usedMB = $totalMB - $availMB
    $usedPct = [math]::Round(100 * $usedMB / $totalMB, 1)
    $wsSum = MB (($procs | Measure-Object WorkingSet64 -Sum).Sum)
    $privSum = MB (($procs | Measure-Object PrivateMemorySize64 -Sum).Sum)
    $nonpaged = MB $mem.PoolNonpagedBytes
    $paged = MB $mem.PoolPagedBytes
    $cache = MB $mem.CacheBytes
    # Used memory that no process working set, kernel pool or file cache explains:
    # usually VMs (vmmem / Hyper-V / WSL), drivers, or memory locked by drivers.
    $unaccounted = $usedMB - $wsSum - $nonpaged - $paged - $cache

    $topWs = ($procs | Sort-Object WorkingSet64 -Descending | Select-Object -First 5 |
      ForEach-Object { '{0}:{1}' -f $_.ProcessName, (MB $_.WorkingSet64) }) -join ' '
    $topPriv = ($procs | Sort-Object PrivateMemorySize64 -Descending | Select-Object -First 5 |
      ForEach-Object { '{0}:{1}' -f $_.ProcessName, (MB $_.PrivateMemorySize64) }) -join ' '

    $now = Get-Date
    $row = '{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},"{13}","{14}"' -f `
      $now.ToString('yyyy-MM-dd HH:mm:ss'), $totalMB, $availMB, $usedPct, (MB $mem.CommittedBytes), (MB $mem.CommitLimit),
      $cache, $nonpaged, $paged, (MB $mem.ModifiedPageListBytes), $wsSum, $privSum, $unaccounted, $topWs, $topPriv
    Add-Content -Path $log -Value $row -Encoding utf8

    $line = '{0}  used {1}%  avail {2} MB  nonpaged {3} MB  paged {4} MB  unaccounted {5} MB' -f `
      $now.ToString('HH:mm'), $usedPct, $availMB, $nonpaged, $paged, $unaccounted
    if ($usedPct -ge $alertPercent) { Write-Host $line -ForegroundColor Red } else { Write-Host $line }

    if ($usedPct -ge $alertPercent -and ($now - $lastSnapshot).TotalMinutes -ge 10) {
      $lastSnapshot = $now
      $snap = Join-Path $snapDir ($now.ToString('yyyyMMdd-HHmmss') + '.txt')
      "Snapshot $now  used $usedPct%  available $availMB MB" | Out-File $snap -Encoding utf8
      "Nonpaged pool $nonpaged MB, paged pool $paged MB, cache $cache MB, unaccounted $unaccounted MB" | Add-Content $snap -Encoding utf8
      '' | Add-Content $snap
      $procs | Sort-Object PrivateMemorySize64 -Descending | Select-Object -First 40 Id, ProcessName,
        @{n = 'WorkingSetMB'; e = { MB $_.WorkingSet64 } }, @{n = 'PrivateMB'; e = { MB $_.PrivateMemorySize64 } },
        @{n = 'Handles'; e = { $_.HandleCount } }, StartTime |
        Format-Table -AutoSize | Out-String -Width 200 | Add-Content $snap -Encoding utf8
      Write-Host "  -> high memory: snapshot saved to $snap" -ForegroundColor Yellow
    }
  } catch {
    Write-Host ("Error: " + $_.Exception.Message) -ForegroundColor Yellow
  }
  Start-Sleep -Seconds $intervalSeconds
}
