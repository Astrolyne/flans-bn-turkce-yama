param(
    [string]$GameDir = ""
)

$ErrorActionPreference = "Stop"

function Resolve-FlansBnDir {
    param([string]$ExplicitDir)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitDir)) {
        if (Test-Path -LiteralPath (Join-Path $ExplicitDir "Flan's BN.exe")) {
            return (Resolve-Path -LiteralPath $ExplicitDir).Path
        }
        throw "Verilen klasorde 'Flan's BN.exe' bulunamadi: $ExplicitDir"
    }

    $curlyName = "Flan" + [char]0x2018 + "s BN"
    $asciiName = "Flan's BN"
    $candidates = New-Object System.Collections.Generic.List[string]

    try {
        $steamPath = (Get-ItemProperty -LiteralPath "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue).SteamPath
        if (-not [string]::IsNullOrWhiteSpace($steamPath)) {
            $steamNorm = $steamPath -replace "/", "\"
            $candidates.Add((Join-Path $steamNorm "steamapps\common\$curlyName"))
            $candidates.Add((Join-Path $steamNorm "steamapps\common\$asciiName"))

            $vdf = Join-Path $steamNorm "steamapps\libraryfolders.vdf"
            if (Test-Path -LiteralPath $vdf) {
                $content = Get-Content -LiteralPath $vdf -Raw -Encoding UTF8
                foreach ($m in [regex]::Matches($content, '"path"\s*"([^"]+)"')) {
                    $lib = $m.Groups[1].Value -replace '\\\\', '\'
                    $candidates.Add((Join-Path $lib "steamapps\common\$curlyName"))
                    $candidates.Add((Join-Path $lib "steamapps\common\$asciiName"))
                }
            }
        }
    } catch { }

    foreach ($drv in @("C:", "D:", "E:", "F:", "G:")) {
        $candidates.Add("$drv\SteamLibrary\steamapps\common\$curlyName")
        $candidates.Add("$drv\SteamLibrary\steamapps\common\$asciiName")
        $candidates.Add("$drv\Program Files (x86)\Steam\steamapps\common\$curlyName")
    }

    foreach ($cand in $candidates) {
        try {
            if (Test-Path -LiteralPath (Join-Path $cand "Flan's BN.exe")) {
                return (Resolve-Path -LiteralPath $cand).Path
            }
        } catch { }
    }

    throw "Flan's BN kurulum klasoru otomatik bulunamadi."
}

$targetDir = Resolve-FlansBnDir -ExplicitDir $GameDir
Write-Host "[TR] Kaldirma hedefi: $targetDir"

if (Get-Process -Name "Flan's BN" -ErrorAction SilentlyContinue) {
    throw "Oyun su anda calisiyor! Lutfen once Flan's BN'yi kapatin."
}
if (Get-Process -Name "TheSecretRoom" -ErrorAction SilentlyContinue) {
    throw "TheSecretRoom su anda calisiyor! Lutfen once kapatin."
}

function Remove-PatchFromDir {
    param(
        [string]$BaseDir,
        [string]$PluginFolderName,
        [string]$Label
    )
    # STRICT ALLOWLIST ONLY — NEVER touch game Data, original DLLs, exe, UnityPlayer, or saves!
    $allowFiles = @(
        ".doorstop_version",
        "doorstop_config.ini",
        "winhttp.dll",
        "BepInEx\LogOutput.log",
        "BepInEx\LogOutput.log.1",
        "BepInEx\ErrorLog.log",
        "BepInEx\config\BepInEx.cfg"
    )
    foreach ($rel in $allowFiles) {
        $fp = Join-Path $BaseDir $rel
        if (Test-Path -LiteralPath $fp) {
            Remove-Item -LiteralPath $fp -Force
            Write-Host "[TR] ($Label) Silindi: $rel"
        }
    }

    # Remove BepInEx rotated preloader_*.log files if any exist
    $bepDir = Join-Path $BaseDir "BepInEx"
    if (Test-Path -LiteralPath $bepDir) {
        foreach ($pl in (Get-ChildItem -LiteralPath $bepDir -Filter "preloader_*.log" -File -ErrorAction SilentlyContinue)) {
            Remove-Item -LiteralPath $pl.FullName -Force
            Write-Host "[TR] ($Label) Silindi: BepInEx\$($pl.Name)"
        }
    }

    $allowDirs = @(
        "BepInEx\plugins\$PluginFolderName",
        "BepInEx\core",
        "BepInEx\cache",
        "BepInEx\patchers"
    )
    foreach ($rel in $allowDirs) {
        $dp = Join-Path $BaseDir $rel
        if (Test-Path -LiteralPath $dp) {
            Remove-Item -LiteralPath $dp -Recurse -Force
            Write-Host "[TR] ($Label) Silindi: $rel"
        }
    }

    # Remove empty BepInEx parent directories ONLY if empty (leaves any user-installed third-party plugins intact!)
    foreach ($rel in @("BepInEx\plugins", "BepInEx\config", "BepInEx")) {
        $dp = Join-Path $BaseDir $rel
        if (Test-Path -LiteralPath $dp) {
            $items = Get-ChildItem -LiteralPath $dp -Force -ErrorAction SilentlyContinue
            if ($null -eq $items -or $items.Count -eq 0) {
                Remove-Item -LiteralPath $dp -Force
                Write-Host "[TR] ($Label) Bos klasor silindi: $rel"
            }
        }
    }
}

Remove-PatchFromDir -BaseDir $targetDir -PluginFolderName "FlansBN_Turkish" -Label "Ana"

$secretDir = Join-Path $targetDir "Secret"
if (Test-Path -LiteralPath $secretDir) {
    Remove-PatchFromDir -BaseDir $secretDir -PluginFolderName "FlansBN_SecretTurkish" -Label "Secret"
}

Write-Host "[TR] Turkce yama temizce kaldirildi. Oyun ve kayit dosyalari tamamen orijinal."
