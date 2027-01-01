param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-Fa-f]{40}$')][string]$Thumbprint,
    [string]$Compiler = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$ErrorActionPreference = 'Stop'
$tool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
if (!$tool -or !(Test-Path $Compiler)) { throw 'Windows SDK and Inno Setup 6 required' }
$cert = Get-Item "Cert:\CurrentUser\My\$Thumbprint"
if (!$cert.HasPrivateKey -or $cert.Subject -ne 'CN=Antilop Games' -or $cert.NotAfter -le (Get-Date)) { throw 'Invalid signer' }
function Confirm-ReleaseFile([string]$Path) {
    $sig = Get-AuthenticodeSignature -LiteralPath $Path
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Thumbprint -ne $Thumbprint -or !$sig.TimeStamperCertificate) {
        throw "Signature check failed for $Path"
    }
}
Push-Location "$PSScriptRoot\.."
try {
    dotnet build src/AntilopCleaner.App -c Release -p:DebugType=none -o dist --no-incremental
    if ($LASTEXITCODE) { throw 'Build failed' }
    $timestamp = 'http://timestamp.digicert.com'
    & $tool.FullName sign /sha1 $Thumbprint /fd SHA256 /tr $timestamp /td SHA256 /d 'Antilop Cleaner' dist/AntilopCleaner.exe
    if ($LASTEXITCODE) { throw 'App signing failed' }
    Confirm-ReleaseFile 'dist/AntilopCleaner.exe'
    $command = '/SAntilopSign=$q' + $tool.FullName + '$q sign /sha1 ' + $Thumbprint + ' /fd SHA256 /tr ' + $timestamp + ' /td SHA256 $f'
    & $Compiler /DSignRelease $command installer/Antilop.iss
    if ($LASTEXITCODE) { throw 'Installer signing failed' }
    Confirm-ReleaseFile 'dist/Antilop Cleaner Setup.exe'
    $version = (Get-Item 'dist/Antilop Cleaner Setup.exe').VersionInfo.ProductVersion.Trim()
    Copy-Item -LiteralPath 'dist/Antilop Cleaner Setup.exe' -Destination "dist/Antilop-Cleaner-Setup-v$version.exe"
    $file = (Resolve-Path "dist/Antilop-Cleaner-Setup-v$version.exe").Path
    $key = [System.Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
    try {
        $algorithm = [System.Security.Cryptography.HashAlgorithmName]::SHA256
        $padding = [System.Security.Cryptography.RSASignaturePadding]::Pkcs1
        $bytes = [IO.File]::ReadAllBytes($file)
        $signature = $key.SignData($bytes, $algorithm, $padding)
        if ($signature.Length -ne 384 -or !$key.VerifyData($bytes, $signature, $algorithm, $padding)) { throw 'Invalid detached signature' }
        [IO.File]::WriteAllBytes("$file.sig", $signature)
    } finally { $key.Dispose() }
} finally { Pop-Location }
