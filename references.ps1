$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$win="$env:windir\System32\WinMetadata"
$refs=@("/reference:$fx\System.Runtime.WindowsRuntime.dll","/reference:$win\Windows.Foundation.winmd","/reference:$win\Windows.Media.winmd","/reference:$fx\System.Runtime.dll")

$refs+=@("/reference:$fx\System.Threading.Tasks.dll","/reference:$fx\System.Runtime.InteropServices.WindowsRuntime.dll")
