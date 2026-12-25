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

    # Steam Registry + libraryfolders.vdf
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

    # Common fixed drives fallback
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

    throw "Flan's BN kurulum klasoru otomatik bulunamadi. Ornek kullanim: kur.bat -GameDir `"D:\SteamLibrary\steamapps\common\$curlyName`""
}

function Copy-DirContentsLiteral {
    param(
        [string]$SrcDir,
        [string]$DstDir
    )
    New-Item -ItemType Directory -Force -Path $DstDir | Out-Null
    foreach ($item in (Get-ChildItem -LiteralPath $SrcDir -Force)) {
        $target = Join-Path $DstDir $item.Name
        if ($item.PSIsContainer) {
            Copy-DirContentsLiteral -SrcDir $item.FullName -DstDir $target
        } else {
            Copy-Item -LiteralPath $item.FullName -Destination $target -Force
        }
    }
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$pkgRoot = Split-Path -Parent $scriptDir
$payloadDir = Join-Path $pkgRoot "payload"

if (-not (Test-Path -LiteralPath $payloadDir)) {
    throw "Paket 'payload' klasoru eksik: $payloadDir"
}

$targetDir = Resolve-FlansBnDir -ExplicitDir $GameDir
Write-Host "[TR] Hedef oyun klasoru: $targetDir"

# Check if game or Secret Room is running
if (Get-Process -Name "Flan's BN" -ErrorAction SilentlyContinue) {
    throw "Oyun su anda calisiyor! Lutfen once Flan's BN'yi kapatin."
}
if (Get-Process -Name "TheSecretRoom" -ErrorAction SilentlyContinue) {
    throw "TheSecretRoom su anda calisiyor! Lutfen once kapatin."
}

# Copy ONLY allowlisted payload entries (never overwrite game exe, UnityPlayer, Data, or Secret original assets)
$rootFiles = @(".doorstop_version", "doorstop_config.ini", "winhttp.dll")
foreach ($rf in $rootFiles) {
    $src = Join-Path $payloadDir $rf
    if (Test-Path -LiteralPath $src) {
        Copy-Item -LiteralPath $src -Destination (Join-Path $targetDir $rf) -Force
    }
}

$bepSrcCore = Join-Path $payloadDir "BepInEx\core"
$bepDstCore = Join-Path $targetDir "BepInEx\core"
if (-not (Test-Path -LiteralPath $bepSrcCore)) {
    throw "BepInEx\core payload eksik: $bepSrcCore"
}
Copy-DirContentsLiteral -SrcDir $bepSrcCore -DstDir $bepDstCore

$plugSrc = Join-Path $payloadDir "BepInEx\plugins\FlansBN_Turkish"
$plugDst = Join-Path $targetDir "BepInEx\plugins\FlansBN_Turkish"
if (-not (Test-Path -LiteralPath $plugSrc)) {
    throw "FlansBN_Turkish plugin payload eksik: $plugSrc"
}
if (Test-Path -LiteralPath $plugDst) {
    Remove-Item -LiteralPath $plugDst -Recurse -Force
}
Copy-DirContentsLiteral -SrcDir $plugSrc -DstDir $plugDst

# Optional companion install for Secret\TheSecretRoom.exe (reuses same BepInEx core; zero original Secret files modified!)
$secretDir = Join-Path $targetDir "Secret"
$secretPlugSrc = Join-Path $pkgRoot "payload_secret\BepInEx\plugins\FlansBN_SecretTurkish"
if ((Test-Path -LiteralPath (Join-Path $secretDir "TheSecretRoom.exe")) -and (Test-Path -LiteralPath $secretPlugSrc)) {
    foreach ($rf in $rootFiles) {
        $src = Join-Path $payloadDir $rf
        if (Test-Path -LiteralPath $src) {
            Copy-Item -LiteralPath $src -Destination (Join-Path $secretDir $rf) -Force
        }
    }
    $secBepCore = Join-Path $secretDir "BepInEx\core"
    Copy-DirContentsLiteral -SrcDir $bepSrcCore -DstDir $secBepCore

    $secPlugDst = Join-Path $secretDir "BepInEx\plugins\FlansBN_SecretTurkish"
    if (Test-Path -LiteralPath $secPlugDst) {
        Remove-Item -LiteralPath $secPlugDst -Recurse -Force
    }
    Copy-DirContentsLiteral -SrcDir $secretPlugSrc -DstDir $secPlugDst
    Write-Host "[TR] Secret\TheSecretRoom Turkce yamasi da kuruldu."
}

Write-Host "[TR] Kurulum basarili! Oyunu acip Ayarlar -> Dil secenegini 'Turkce' yapin."
Write-Host "[TR] Not: Orijinal DLL, Unity varliklari ve kayit dosyalari DEGISTIRILMEDI."
