$dir = "e:/Quark/AggPanSearch/Publish/Admin"
Add-Type -Path "$dir/Microsoft.Extensions.Logging.Abstractions.dll"
Add-Type -Path "$dir/Microsoft.Extensions.Logging.dll"
Add-Type -Path "$dir/Microsoft.Extensions.DependencyInjection.Abstractions.dll"
Add-Type -Path "$dir/Microsoft.Extensions.Options.dll"
Add-Type -Path "$dir/Microsoft.Extensions.Primitives.dll"
Add-Type -Path "$dir/MySqlConnector.dll"

$connStr = "server=localhost;database=pansearch;user=root;password=123456;port=3306;charset=utf8mb4"
$conn = New-Object MySqlConnector.MySqlConnection($connStr)
$conn.Open()
Write-Output ("connected: " + $conn.ServerVersion)
$cmd = $conn.CreateCommand()
$cmd.CommandText = "SELECT F_Id,F_UserName,F_RealName,F_Password,F_UserSalt,F_UserStatus FROM sysuser LIMIT 20"
$reader = $cmd.ExecuteReader()
while ($reader.Read()) {
    $cols = @()
    for ($i = 0; $i -lt $reader.FieldCount; $i++) {
        $val = $reader.GetValue($i)
        $cols += (($reader.GetName($i)) + "=" + $val)
    }
    Write-Output ($cols -join " | ")
}
$reader.Close()
$conn.Close()