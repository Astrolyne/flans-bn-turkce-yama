# Flan's BN — Türkçe Yama (V1.0)

*Flan's BN* (ana hikâye, ortak arayüz, kartlar, olaylar, röportajlar, jenerik, Rogue modu) ve *The Secret Room* için **Astrolyne Fansub** tarafından hazırlanan **açık kaynak** Türkçe yama projesi.

Çeviri doğrudan geliştiricinin asıl dili olan Çinceden, mevcut 6 orijinal dile (`CN`, `EN`, `JP`, `KR`, `RUS`, `Sp`) **hiç dokunmadan** bağımsız **7. dil slotu (`Türkçe`)** olarak eklenir.

---

## Ekran Görüntüleri

| Kurulum — Kapalı Nüsha | Kurulum — Açık Kitap |
| :---: | :---: |
| <img src="screenshots/kurulum-kapak.png" alt="Flan's BN Türkçe Yama Kurulum Kapağı" height="320"> | <img src="screenshots/kurulum-acik.png" alt="Flan's BN Türkçe Yama Kurulum Ekranı" height="320"> |

| Oyun İçi — Diyalog | Oyun İçi — Hikâye Olayı |
| :---: | :---: |
| <img src="screenshots/oyun-ici-diyalog.jpg" alt="Flan's BN Türkçe Diyalog" width="440"> | <img src="screenshots/oyun-ici-etkinlik.jpg" alt="Flan's BN Türkçe Hikâye Olayı" width="440"> |

---

## Özellikler
- **4.409** doğrulanan metin satırı (`tr/`, `24` veri paketi + `config.json`) + *The Secret Room* (`tr_secret/secret_room.json`)
- **24** adet yalnızca metin içeren şeffaf Türkçe görsel/mühür katmanı (`overlays/`) — çalışma anında bellekte birleştirilir
- Oyunun piksel yazı tiplerinde eksik olan **`İ, ı, Ş, ş`** karakterleri için piksel-eşleşik SDF glif sentezi
- Orijinal oyun DLL'lerine, Unity `.assets` dosyalarına ve kayıt/ayar dosyalarına (`FlanBN_*.json`) **hiç dokunulmaz**
- Beyaz listeli kaldırma ile tek tıkla tamamen geri alınabilir (`3.` parti modlara dokunulmaz)

---

## Kurulum (2 Seçenek)

### 1) Kurulum Sihirbazı (`FlansBN-TR-Kurulum.exe`)
1. Releases bölümünden `FlansBN-TR-Kurulum.exe` dosyasını indirin (oyun kapalı olsun).
2. Açıp **`Okumaya Başla`** dedikten sonra oyun klasörünü kontrol edin (Steam kütüphanesini otomatik bulur; farklı yerdeyse `Gözat` ile seçin).
3. Ortadaki **`KUR`** küresine tıklayın (*Secret Room* kuruluysa kutucuğu işaretli bırakabilirsiniz).
4. Oyunu açıp **Ayarlar → Dil → `Türkçe`** seçeneğini seçin.

### 2) Kurulum `.exe` Olmadan Şeffaf Yöntem (`FlansBN-TR-Portable-v1.0.zip`)
`.exe` çalıştırmak istemeyenler için aynı yamanın yalnızca okunabilir betiklerden (`kur.bat`, `kaldir.bat`, `scripts/install.ps1`, `scripts/uninstall.ps1`), JSON çeviri paketlerinden, şeffaf PNG katmanlarından ve resmî `BepInEx 5.4.23.5` dosyalarından oluşan taşınabilir sürümüdür.

---

## VirusTotal / Windows Defender Yanlış Pozitif (False Positive) Notu
`FlansBN-TR-Kurulum.exe`, dijital imzasız bir `.NET Framework` tek-dosya paketidir ve içinde resmî `BepInEx 5.4.23.5` (`winhttp.dll` proxy yükleyicisi ve `0Harmony.dll`), çeviri paketleri, font ve ses efektleri sıkıştırılmış hâlde gömülüdür. Bu nedenle bazı güvenlik yazılımlarının **yapay zekâ / makine öğrenimi (ML)** katmanları (`Wacatac.B!ml`, `Static AI`, `ML:MSIL/Generic` vb.) yanlış pozitif uyarı verebilir.

- Tüm eklenti ve kurulum kaynak kodu bu depoda açıkça incelenebilir (`plugin/src/`, `plugin_secret/src/`, `setup_exe/Program.cs`, `installer/`).
- `.exe` kullanmak istemeyenler doğrudan `FlansBN-TR-Portable-v1.0.zip` sürümünü tercih edebilir.
- Yayınlanan tüm dosyaların SHA-256 doğrulama özetleri [`SHA256SUMS.txt`](SHA256SUMS.txt) dosyasındadır.

---

## Klasör Yapısı
- `plugin/` — Ana oyun BepInEx eklentisi (`FlansBN.Turkish.dll`, `v1.0.0`)
- `plugin_secret/` — *The Secret Room* eklentisi (`FlansBN.SecretTurkish.dll`, `v1.0.0`, Harmony'siz)
- `tr/` — Ana oyun ve Rogue modu Türkçe JSON paketleri (`24` veri paketi + `config.json`)
- `tr_secret/` — *The Secret Room* Türkçe JSON paketi
- `overlays/` — `24` şeffaf Türkçe metin katmanı ve `manifest.json`
- `installer/` — Portable sürümün okunabilir kurulum/kaldırma betikleri (`kur.bat`, `kaldir.bat`, `scripts/*.ps1`, `KURULUM.txt`)
- `setup_exe/` — Kurulum sihirbazı kaynak kodu (`Program.cs`, `build_setup.py`) *(oyundan çıkarılan görsel/ses varlıkları telif nedeniyle depoya eklenmemiştir)*
- `glossary/` — Touhou ve oyun mekaniği Türkçe terim sözlüğü
- `tools/` — Çıkarım ve çeviri kalite doğrulama betikleri

---

## Kaynaktan Derleme
Gereksinimler: **.NET 8 SDK** (veya `netstandard2.1` uyumlu `dotnet`), **resmî `BepInEx 5.4.23.5`** çekirdek DLL'leri ve yasal olarak sahip olduğunuz *Flan's BN* kopyasının `Managed\` klasörü.

```powershell
dotnet build plugin\FlansBN.Turkish.csproj -c Release `
  -p:GameDir="<Oyun Klasörü>" `
  -p:BepInExCoreDir="<BepInEx\core Klasörü>"

dotnet build plugin_secret\FlansBN.SecretTurkish.csproj -c Release `
  -p:GameDir="<Oyun Klasörü>" `
  -p:BepInExCoreDir="<BepInEx\core Klasörü>"
```

Çeviri kalite doğrulaması:
```powershell
python -B tools\validate_translation.py --root "."
```

---

## Telif & Teşekkür
- *Flan's BN* ve *The Secret Room*, **Geism x Nyads**'in fikrî mülkiyetidir. Bu depoda hiçbir orijinal oyun dosyası, oyun içi görsel/ses varlığı veya kayıt dosyası bulunmaz.
- Yükleyici olarak değiştirilmemiş resmî **BepInEx 5.4.23.5** kullanılır (`SHA-256: 82f9878551030f54657792c0740d9d51a09500eeae1fba21106b0c441e6732c4`).
- Bu depodaki kaynak kodları **MIT Lisansı** ile paylaşılmaktadır ([`LICENSE`](LICENSE)).

— **Astrolyne Fansub**
