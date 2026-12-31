# Minimal trusted xq/1 participant for environments which permit local .ps1 files.
$ErrorActionPreference='Stop'
$utf8=[Text.UTF8Encoding]::new($false)
$reader=[IO.StreamReader]::new([Console]::OpenStandardInput(),$utf8)
$writer=[IO.StreamWriter]::new([Console]::OpenStandardOutput(),$utf8)
$writer.AutoFlush=$true
while ($null -ne ($line=$reader.ReadLine())) {
    $q=$line | ConvertFrom-Json
    if ($q.protocol -ne 'xq/1') { throw 'Unexpected protocol' }
    $reply=if ($q.type -eq 'start') { @{id=$q.id;ready=$true} } else { @{id=$q.id;move=$q.legal[0]} }
    $writer.WriteLine(($reply | ConvertTo-Json -Compress))
}
