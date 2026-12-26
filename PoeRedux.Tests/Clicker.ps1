# Uses the window of a process as a screen reader does: finds a control by its name and clicks it. For ReleaseWindowTests.
# UI Automation comes with Windows PowerShell, and a test project for all systems cannot refer to it.
# Reads one line for each step, "<wait|click|on|off> <name>", and answers "ok" or "FAIL ..." with the names it can see.
param([int] $Of)
$ErrorActionPreference = 'Stop'
# Not the encoding of the console: names can be Vietnamese.
$utf8 = New-Object Text.UTF8Encoding $false
$in = New-Object IO.StreamReader ([Console]::OpenStandardInput()), $utf8
$out = New-Object IO.StreamWriter ([Console]::OpenStandardOutput()), $utf8
$out.AutoFlush = $true
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]
$tree = [Windows.Automation.TreeScope]
$window = New-Object Windows.Automation.PropertyCondition $A::ProcessIdProperty, $Of

function Controls {
    foreach ($top in $A::RootElement.FindAll($tree::Children, $window)) {
        $top.FindAll($tree::Descendants, [Windows.Automation.Condition]::TrueCondition)
    }
}

function Pattern($control, $kind) {
    $found = $null
    if ($control.TryGetCurrentPattern($kind::Pattern, [ref] $found)) { $found }
}

# A text can have the name of a button too, so only what can be used in this way counts.
function Use($step, $name) {
    foreach ($control in Controls) {
        try {
            if ($control.Current.Name -ne $name -or -not $control.Current.IsEnabled -or $control.Current.IsOffscreen) { continue }
            if ($step -eq 'wait') { return $true }
            $toggle = Pattern $control ([Windows.Automation.TogglePattern])
            if ($step -in 'on', 'off') {
                if (-not $toggle) { continue }
                if ("$($toggle.Current.ToggleState)" -ne $step) { $toggle.Toggle() }
                return $true
            }
            $select = Pattern $control ([Windows.Automation.SelectionItemPattern])
            if ($select) { $select.Select(); return $true }
            $invoke = Pattern $control ([Windows.Automation.InvokePattern])
            if ($invoke) { $invoke.Invoke(); return $true }
        } catch [Windows.Automation.ElementNotAvailableException] { } # it went away since it was listed
    }
    $false
}

while ($null -ne ($line = $in.ReadLine())) {
    $step, $name = $line -split ' ', 2
    $answer = $null
    try {
        $until = [DateTime]::UtcNow.AddSeconds(20)
        while (-not (Use $step $name)) {
            if ([DateTime]::UtcNow -gt $until) {
                $seen = Controls | ForEach-Object { try { "$($_.Current.Name) [$($_.Current.ControlType.ProgrammaticName), on: $($_.Current.IsEnabled), hidden: $($_.Current.IsOffscreen)]" } catch { } }
                $answer = "FAIL cannot $step '$name'. There are: " + (($seen | Select-Object -Unique) -join '; ')
                break
            }
            Start-Sleep -Milliseconds 200
        }
        if (-not $answer) { $answer = 'ok' }
    } catch { $answer = "FAIL $step '$name': $_" }
    $out.WriteLine(($answer -replace '\s+', ' '))
}
