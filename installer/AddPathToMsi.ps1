param(
    [Parameter(Mandatory = $true)]
    [string] $MsiPath
)

$ErrorActionPreference = 'Stop'
$installer = New-Object -ComObject WindowsInstaller.Installer
$database = $installer.OpenDatabase((Resolve-Path -LiteralPath $MsiPath).Path, 1)

function Invoke-MsiSql([string] $Sql, [switch] $ReadRow) {
    $view = $database.OpenView($Sql)
    try {
        $null = $view.Execute()
        if ($ReadRow) {
            $record = $view.Fetch()
            if (-not $record) { throw "No matching MSI record: $Sql" }
            $record.StringData(1)
        }
    }
    finally {
        $null = $view.Close()
    }
}

$fileView = $database.OpenView('SELECT `FileName`, `Component_` FROM `File`')
try {
    $null = $fileView.Execute()
    $component = $null
    while ($file = $fileView.Fetch()) {
        if (($file.StringData(1) -split '\|')[-1] -ieq 'zpe.exe') {
            $component = $file.StringData(2)
            break
        }
    }
}
finally {
    $null = $fileView.Close()
}

if (-not $component) {
    throw 'zpe.exe was not found in the MSI File table.'
}

$directory = Invoke-MsiSql ('SELECT `Directory_` FROM `Component` WHERE `Component` = ''{0}''' -f $component) -ReadRow

# MSI appends this directory to the user PATH and removes the entry on uninstall.
Invoke-MsiSql 'DELETE FROM `Environment` WHERE `Environment` = ''ZpeUserPath'''
Invoke-MsiSql ('INSERT INTO `Environment` (`Environment`, `Name`, `Value`, `Component_`) VALUES (''ZpeUserPath'', ''=-Path'', ''[~];[{0}]'', ''{1}'')' -f $directory, $component)
$null = $database.Commit()
