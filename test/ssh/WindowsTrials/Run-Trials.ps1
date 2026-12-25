#Requires -Version 7.0
<#
Runs each named trial as NT AUTHORITY\SYSTEM through a one-off scheduled task and prints its log.
A trial fails only when the program could not run it to its end; refused Windows calls are results.
#>
param(
    [Parameter(Mandatory)] [string] $Executable,
    [Parameter(Mandatory)] [string] $LogDirectory,
    # The trial that needs the Native AOT build of the program is s7.
    [Parameter(Mandatory)] [string] $AotExecutable,
    [string[]] $Trials = @('s0', 's4a', 's4b', 's5', 's7', 's10', 's1', 's2', 's3', 's6', 's4', 's8')
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $LogDirectory | Out-Null
$failed = @()

foreach ($trial in $Trials) {
    $log = Join-Path $LogDirectory "$trial.log"
    $marker = "$log.exit"
    $task = "gbtrial-$trial"
    $action = New-ScheduledTaskAction -Execute ($trial -eq 's7' ? $AotExecutable : $Executable) -Argument "$trial --log `"$log`""
    $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 8)
    Register-ScheduledTask -TaskName $task -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    Start-ScheduledTask -TaskName $task

    # 267009 means running, 267011 means not yet run.
    $deadline = (Get-Date).AddMinutes(9)
    do {
        Start-Sleep -Seconds 2
        $result = (Get-ScheduledTaskInfo -TaskName $task).LastTaskResult
        $state = (Get-ScheduledTask -TaskName $task).State
        $finished = (Test-Path $marker) -or ($state -eq 'Ready' -and $result -notin 267009, 267011)
    } until ($finished -or (Get-Date) -gt $deadline)

    Start-Sleep -Seconds 2
    $result = (Get-ScheduledTaskInfo -TaskName $task).LastTaskResult
    Write-Host "::group::$trial (task result $result)"
    if (Test-Path $log) { Get-Content $log } else { Write-Host 'no log was written' }
    Write-Host '::endgroup::'
    Unregister-ScheduledTask -TaskName $task -Confirm:$false

    if (-not $finished -or $result -ne 0) { $failed += "$trial ($result)" }
}

if ($failed.Count -gt 0) {
    Write-Error "Trials that did not run to their end: $($failed -join ', ')"
}
