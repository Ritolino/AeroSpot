<#
.SYNOPSIS
    Compila e pubblica AeroSpot in modalità Self-Contained per Windows (win-x64).
.DESCRIPTION
    Esegue i test di regressione, aggiorna la documentazione HTML offline, compila
    AeroSpot.Host e AeroSpot.Worker nella medesima cartella di distribuzione (runtime condiviso)
    e genera il pacchetto zip portable pronto al rilascio con checksum SHA-256.
.PARAMETER Configuration
    Configurazione di compilazione (predefinito: Release).
.PARAMETER Runtime
    Target Runtime Identifier (predefinito: win-x64).
.PARAMETER Version
    Versione di release (predefinito: letta da Directory.Build.props, fallback 1.7.0).
.PARAMETER NoReadyToRun
    Disabilita la precompilazione AOT ReadyToRun (predefinita attiva).
.PARAMETER OutDir
    Cartella di destinazione dei binari pubblicati.
.PARAMETER SkipTests
    Se saltare l'esecuzione preventiva dei test unitari (predefinito: $false).
.PARAMETER NoInstaller
    Salta la compilazione dell'installer Inno Setup (.exe).
.PARAMETER CreateZip
    Genera opzionalmente anche l'archivio ZIP portable secondario.
#>
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$Version = "",
    [switch]$NoReadyToRun,
    [string]$OutDir = "",
    [switch]$SkipTests,
    [switch]$NoInstaller,
    [switch]$CreateZip
)

$ReadyToRun = -not $NoReadyToRun
$CreateInstaller = -not $NoInstaller

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = (Resolve-Path "$PSScriptRoot\..").Path

if ([string]::IsNullOrWhiteSpace($Version)) {
    $propsPath = Join-Path $repoRoot "Directory.Build.props"
    if (Test-Path $propsPath) {
        [xml]$propsXml = Get-Content $propsPath
        $Version = $propsXml.Project.PropertyGroup.Version
    }
    if ([string]::IsNullOrWhiteSpace($Version)) {
        $Version = "2.1.0"
    }
}
$dotnet = "dotnet"
$localDotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
if (Test-Path $localDotnet) {
    $dotnet = $localDotnet
    $env:PATH = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:PATH"
    $env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet"
}

if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $repoRoot "bin\$Configuration\publish"
}

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "   AeroSpot - Procedura di Pubblicazione e Build Release  " -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "Versione:       $Version"
Write-Host "Configurazione: $Configuration"
Write-Host "Runtime Target: $Runtime"
Write-Host "ReadyToRun:     $ReadyToRun"
Write-Host "Cartella Out:   $OutDir"
Write-Host "Root Repo:      $repoRoot"
Write-Host "=========================================================="

# 1. Aggiornamento Documentazione HTML Offline
Write-Host "`n[1/5] Generazione documentazione HTML offline..." -ForegroundColor Yellow
& "$repoRoot\scripts\make-instructions-html.ps1"

# 2. Esecuzione Test di Regressione
if (-not $SkipTests) {
    Write-Host "`n[2/5] Esecuzione suite test completa..." -ForegroundColor Yellow
    & $dotnet test "$repoRoot\AeroSpot.sln" -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Test falliti! La compilazione di rilascio è stata interrotta."
    }
    Write-Host "Tutti i test sono stati superati con successo." -ForegroundColor Green
} else {
    Write-Host "`n[2/5] Test ignorati su richiesta (-SkipTests)." -ForegroundColor DarkGray
}

# 3. Pulizia e Preparazione Cartella di Destinazione
Write-Host "`n[3/5] Pulizia cartella di destinazione: $OutDir" -ForegroundColor Yellow
if (Test-Path $OutDir) {
    Remove-Item -Recurse -Force $OutDir
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$appDir = Join-Path $OutDir "app"
New-Item -ItemType Directory -Force -Path $appDir | Out-Null

# 4. Pubblicazione Host e Worker (Sottocartella app/, runtime condiviso)
Write-Host "`n[4/5] Pubblicazione AeroSpot.Host (Self-Contained in app/)..." -ForegroundColor Yellow
$pArgR2R = if ($ReadyToRun) { "true" } else { "false" }

& $dotnet publish "$repoRoot\src\AeroSpot.Host\AeroSpot.Host.csproj" `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishReadyToRun=$pArgR2R `
    -p:PublishSingleFile=false `
    -o $appDir

if ($LASTEXITCODE -ne 0) {
    Write-Error "Pubblicazione di AeroSpot.Host fallita!"
}

Write-Host "`n[4/5] Pubblicazione AeroSpot.Worker (Self-Contained in app/, runtime condiviso)..." -ForegroundColor Yellow
& $dotnet publish "$repoRoot\src\AeroSpot.Worker\AeroSpot.Worker.csproj" `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishReadyToRun=$pArgR2R `
    -p:PublishSingleFile=false `
    -o $appDir

if ($LASTEXITCODE -ne 0) {
    Write-Error "Pubblicazione di AeroSpot.Worker fallita!"
}

Write-Host "`n[4/5] Pubblicazione AeroSpot.Tools (Satellite AI in app/, runtime condiviso)..." -ForegroundColor Yellow
& $dotnet publish "$repoRoot\src\AeroSpot.Tools\AeroSpot.Tools.csproj" `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishReadyToRun=$pArgR2R `
    -p:PublishSingleFile=false `
    -o $appDir

if ($LASTEXITCODE -ne 0) {
    Write-Error "Pubblicazione di AeroSpot.Tools fallita!"
}

# Rimozione simboli di debug .pdb
Get-ChildItem -Path $appDir -Filter "*.pdb" -Recurse | Remove-Item -Force

# Rimozione cartelle satelliti lingue .NET/WPF non necessarie (AeroSpot gestisce localizzazione EN/IT in-memory)
$langCodes = @("cs", "de", "es", "fr", "it", "ja", "ko", "pl", "pt-BR", "ru", "tr", "zh-Hans", "zh-Hant")
foreach ($lc in $langCodes) {
    $sub = Join-Path $appDir $lc
    if (Test-Path $sub) { Remove-Item -Recurse -Force $sub }
}

# Rimozione Docs ridondante dentro app/ se presente
$appDocs = Join-Path $appDir "Docs"
if (Test-Path $appDocs) { Remove-Item -Recurse -Force $appDocs }

$licenseCandidate = Join-Path $repoRoot "LICENSE"
if (Test-Path $licenseCandidate) {
    Copy-Item -Path $licenseCandidate -Destination (Join-Path $appDir "LICENSE") -Force
}

# Inclusione componenti FFmpeg (ffmpeg.exe, ffprobe.exe e librerie) in app/ffmpeg/bin
$ffmpegCandidate = Join-Path $repoRoot "src\AeroSpot.Tools\bin\$Configuration\net10.0-windows10.0.19041.0\ffmpeg"
if (-not (Test-Path $ffmpegCandidate)) {
    $ffmpegCandidate = Join-Path $repoRoot "src\AeroSpot.Worker\bin\$Configuration\net10.0-windows10.0.19041.0\ffmpeg"
}
if (-not (Test-Path $ffmpegCandidate)) {
    $nugetRoot = if (-not [string]::IsNullOrWhiteSpace($env:NUGET_PACKAGES)) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE ".nuget\packages" }
    $ffmpegPkgRoot = Join-Path $nugetRoot "ffmpeginstaller.windows.x64"
    if (Test-Path $ffmpegPkgRoot) {
        $latestPkg = Get-ChildItem -Path $ffmpegPkgRoot -Directory | Sort-Object Name -Descending | Select-Object -First 1
        if ($latestPkg) {
            $ffmpegCandidate = Join-Path $latestPkg.FullName "contentFiles\any\netstandard2.1\ffmpeg"
        }
    }
}
if (Test-Path $ffmpegCandidate) {
    Write-Host "Inclusione binari FFmpeg da $ffmpegCandidate..." -ForegroundColor Cyan
    $appFfmpeg = Join-Path $appDir "ffmpeg"
    if (-not (Test-Path $appFfmpeg)) {
        New-Item -ItemType Directory -Path $appFfmpeg -Force | Out-Null
    }
    Copy-Item -Path "$ffmpegCandidate\*" -Destination $appFfmpeg -Recurse -Force
}

# Compilazione del Launcher nativo pulito AeroSpot.exe nella radice
$launcherExe = Join-Path $OutDir "AeroSpot.exe"
& "$repoRoot\scripts\compile-launcher.ps1" -OutFile $launcherExe -Version $Version

# Compilazione dell'Uninstaller nativo Uninstall.exe nella radice
$uninstallerExe = Join-Path $OutDir "Uninstall.exe"
& "$repoRoot\scripts\compile-uninstaller.ps1" -OutFile $uninstallerExe -Version $Version

$readmeContent = @"
AeroSpot v$Version
=====================================
Avvio rapido: Doppio clic su 'AeroSpot.exe'
Scorciatoia di ricerca: Alt + Spazio
Anteprima QuickLook: Spazio
Chiusura: Clic destro sull'icona nella barra di notifica -> 'Esci da AeroSpot'
Documentazione: Apri 'Docs/instructions.it.html' o 'Docs/instructions.en.html'
GitHub: https://github.com/Ritolino/AeroSpot
"@
Set-Content -Path (Join-Path $OutDir "README.txt") -Value $readmeContent -Encoding utf8

$outDocs = Join-Path $OutDir "Docs"
if (-not (Test-Path $outDocs)) { New-Item -ItemType Directory -Path $outDocs -Force | Out-Null }
Copy-Item -Path "$repoRoot\Docs\instructions.it.html" -Destination $outDocs -Force
Copy-Item -Path "$repoRoot\Docs\instructions.en.html" -Destination $outDocs -Force

# Inclusione script di monitoraggio diagnostico e prestazioni
$outDiag = Join-Path $OutDir "scripts\diagnostics"
if (-not (Test-Path $outDiag)) { New-Item -ItemType Directory -Path $outDiag -Force | Out-Null }
$srcMonitor = Join-Path $repoRoot "scripts\diagnostics\monitor-performance.ps1"
if (Test-Path $srcMonitor) { Copy-Item -Path $srcMonitor -Destination $outDiag -Force }

# Verifica file critici
$hostExe = Join-Path $appDir "AeroSpot.Host.exe"
$workerExe = Join-Path $appDir "AeroSpot.Worker.exe"
$toolsExe = Join-Path $appDir "AeroSpot.Tools.exe"
$ffmpegExe = Join-Path $appDir "ffmpeg\bin\ffmpeg.exe"
$ffprobeExe = Join-Path $appDir "ffmpeg\bin\ffprobe.exe"
$docsIt = Join-Path $OutDir "Docs\instructions.it.html"
$docsEn = Join-Path $OutDir "Docs\instructions.en.html"

if (-not (Test-Path $launcherExe) -or -not (Test-Path $uninstallerExe) -or -not (Test-Path $hostExe) -or -not (Test-Path $workerExe) -or -not (Test-Path $toolsExe) -or -not (Test-Path $ffmpegExe) -or -not (Test-Path $ffprobeExe) -or -not (Test-Path $docsIt) -or -not (Test-Path $docsEn)) {
    Write-Error "Verifica integrità fallita: uno o più file indispensabili non sono presenti nell'output pubblicato!"
}

$totalSize = (Get-ChildItem -Recurse -File $OutDir | Measure-Object -Property Length -Sum).Sum
$totalSizeMb = [Math]::Round($totalSize / 1MB, 2)
Write-Host "`nPubblicazione completata con successo!" -ForegroundColor Green
Write-Host "Dimensione totale cartella non compressa: $totalSizeMb MB ($totalSize bytes)"

# 5. Generazione Installer Inno Setup (.exe), eventuale ZIP e Checksum SHA-256
$distDir = Join-Path $repoRoot "release"
$shaEntries = [System.Collections.Generic.List[string]]::new()

if ($CreateInstaller -or $CreateZip) {
    if (-not (Test-Path $distDir)) {
        New-Item -ItemType Directory -Force -Path $distDir | Out-Null
    }
}

if ($CreateInstaller) {
    Write-Host "`n[5/5] Compilazione Installer Inno Setup 6..." -ForegroundColor Yellow
    $isccCmd = Get-Command iscc -ErrorAction SilentlyContinue
    $isccCandidates = @(
        $(if ($isccCmd) { $isccCmd.Source } else { $null }),
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe",
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path $_) }

    $iscc = $isccCandidates | Select-Object -First 1
    if (-not $iscc) {
        Write-Error "Inno Setup 6 (ISCC.exe) non trovato! Installalo da https://jrsoftware.org/isdl.php oppure passa -NoInstaller."
    }

    $issPath = Join-Path $repoRoot "installer\AeroSpot.iss"
    & $iscc "/DMyAppVersion=$Version" "/DSourceDir=$OutDir" "/DOutputDir=$distDir" $issPath
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Compilazione Inno Setup fallita (ExitCode: $LASTEXITCODE)!"
    }

    $setupName = "AeroSpot-Setup-v$Version-$Runtime.exe"
    $setupPath = Join-Path $distDir $setupName
    if (-not (Test-Path $setupPath)) {
        Write-Error "Installer non trovato dopo compilazione: $setupPath"
    }

    $setupSizeMb = [Math]::Round((Get-Item $setupPath).Length / 1MB, 2)
    $setupHash = (Get-FileHash -Path $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $shaEntries.Add("$setupHash  $setupName")
    Write-Host "Installer creato: $setupPath ($setupSizeMb MB)" -ForegroundColor Green
}

if ($CreateZip) {
    Write-Host "`n[5/5] Compressione archivio ZIP portable..." -ForegroundColor Yellow
    $zipName = "AeroSpot-v$Version-$Runtime-portable.zip"
    $zipPath = Join-Path $distDir $zipName
    if (Test-Path $zipPath) {
        Remove-Item -Force $zipPath
    }

    [System.IO.Compression.ZipFile]::CreateFromDirectory($OutDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

    $zipSize = (Get-Item $zipPath).Length
    $zipSizeMb = [Math]::Round($zipSize / 1MB, 2)
    Write-Host "Archivio creato: $zipPath ($zipSizeMb MB)" -ForegroundColor Green

    $zipHash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $shaEntries.Add("$zipHash  $zipName")
}

if ($shaEntries.Count -gt 0) {
    $shaFile = Join-Path $distDir "SHA256SUMS.txt"
    $shaContent = ($shaEntries -join [Environment]::NewLine) + [Environment]::NewLine
    [System.IO.File]::WriteAllText($shaFile, $shaContent, [System.Text.UTF8Encoding]::new($false))
    Write-Host "Checksum generato in $shaFile" -ForegroundColor Green
}

Write-Host "`n==========================================================" -ForegroundColor Cyan
Write-Host "   Procedura di Build Release Conclusa con Successo!     " -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan
