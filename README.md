# Mehnex FPS Boost Center — Açık Kaynak Sistem, Fan, Donanım & FPS Merkezi

> *"Windows'un zincirlerini kır. Donanımının gerçek gücüne hükmet."*  
> *"Break free from Windows bloat. Unleash your hardware's true power."*

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20x64-0078D6)
![Framework](https://img.shields.io/badge/.NET%20Framework-4.7.2%20WPF-512BD4)
![License](https://img.shields.io/badge/License-MIT-10E88A)
![Version](https://img.shields.io/badge/Release-v2.2.0-38BDF8)

**Mehnex FPS Boost Center**, oyuncular ve ileri düzey Windows kullanıcıları için tamamen **açık kaynaklı**, hafif (~40 MB RAM), reklamsız ve her bilgisayar ile uyumlu hepsi-bir-arada sistem hızlandırma ve donanım kontrol merkezidir.

> **Yayıncı / Geliştirici:** `mehnes_2917`

---

## Öne Çıkan Özellikler (20 Ayrı Sade Menü)

### Genel & Donanım
- **⚡ Hızlandırma Merkezi (BOOST)**: Masaüstü/Laptop otomatik algılama, 0–100 Sistem Puanı analizi, CPU+RAM Benchmark, Ev Modemi vs. İSS Lag Teşhisi, Derin Windows & Ekstrem RAM Optimizasyonu.
- **🌡 Isı & Sensörler**: CPU çekirdek sıcaklıkları, paket gücü (W), her çekirdeğin anlık MHz değeri, GPU HotSpot / VRAM ısısı / kullanılan VRAM (GB), RAM modül ısıları, anakart ve NVMe/SSD sensörleri (PawnIO / LibreHardwareMonitor / HWiNFO64).
- **🌀 Fan Kontrolü**: CPU, Kasa, Egzoz ve GPU fanları için akıllı kilitleme, %30 güvenlik sınırı ve MSI Center fan çakışma önleyici.
- **📊 Donanım Özeti (CPU-Z / GPU-Z + RAM SPD)**: Gerçek SMBus SPD EEPROM üzerinden RAM çip üreticisini (**SK Hynix / Samsung / Micron / Nanya / CXMT**) ve **Die tipini (A-Die, M-Die, B-Die, Rev.A/B/E)**, XMP/EXPO, BIOS sürümü, Secure Boot ve TPM 2.0 durumunu gösterir.

### Oyun & Performans
- **🎮 Gerçek Oyun İçi FPS Göstergesi (HUD)**: Enjeksiyonsuz, anti-cheat güvenli resmi Windows **DXGI ETW Present** FPS motoru; 21 ayrı sensör, frametime grafiği, boyut/renk/font/şeffaflık ayarı ve sürükle-sabitle modu.
- **🚀 Oyun & Ping / Jitter / Sıfır PL Optimizasyonu**: 74+ oyunluk otomatik algılama + özel `.exe` ekleme, oyun açılınca otomatik yüksek öncelik + Standby RAM temizliği + özel ses EQ (oyun kapanınca geri alır); **Ethernet NIC donanım optimizasyonu** (Interrupt Moderation, EEE/Green Ethernet, Flow Control, 1024 RX/TX UDP arabelleği), Windows **UDP URO kapatma**, **TCP RSS / ECN**, **Nagle kapalı**, **QoS DSCP 46**, canlı DNS/Ping/Jitter testi ve Ev Modemi vs. İSS gecikme teşhisi.
- **🔥 AMD Ryzen X3D Merkezi**: Tek-CCD (`5800X3D/7800X3D/9800X3D`) ve Çift-CCD (`7900X3D/7950X3D/9900X3D/9950X3D`) otomatik algılama, VBS/HVCI yönetimi ve oyunları CCD0 3D V-Cache çekirdeklerine sabitleme.
- **🧠 RAM Temizleyici**: Kernel Standby List / WorkingSet / Modified List bellek temizliği, Akıllı Otomatik Temizleyici ve Windows RAM yönetimi düzeltici.
- **🚦 Uygulama Sınırlayıcı**: Arka plan uygulamalarına (Chrome, Discord, Spotify vb.) gerçek Windows **RAM, CPU %, İnternet (QoS), Çekirdek ve GPU / EcoQoS** sınırı koyma.

### Çevre Birimleri & Araçlar
- **🖥 Tüm Cihazlar & Monitörler**: Gerçek monitör çözünürlük/Hz verileri ve kablosuz kulaklık/mouse pil yüzdesi.
- **⌨ Klavye & 800 RGB**: 800 RGB efekti, OpenRGB SDK ile marka bağımsız cihaz kontrolü ve canlı tuş tepkime ölçer.
- **🖱 Mouse & Tepki Ölçer**: Sıfır-tahsisli 8000 Hz destekli canlı Raw Input Polling Rate (Hz/ms) ölçümü ve evrensel Windows fare ayarları.
- **🎧 Kulaklık, Mikrofon & 24+ Oyun EQ**: Tüm ses cihazları, 10-bant canlı EQ (Equalizer APO), oyunlara özel ve kullanıcı tanımlı EQ profilleri.
- **🎬 Ekran Kaydı, SS & 20 dk Instant Replay**: Kayıpsız PNG ekran görüntüsü, 30/60 FPS MP4 kayıt ve son 1–30 dakika geçmişe dönük kayıt + özel kısayol atama.
- **🌐 Canlı Ağ & Disk** • **🔧 Sürücü Merkezi** • **🧬 BIOS & Temizlik** • **🧰 Günlük Araçlar** • **📖 90+ Windows Kısayolu** • **🎨 16 Tema + Özel Tema Stüdyosu + İnce Animasyonlu RGB Pencere Çerçevesi**
- **🔄 Tek Tıkla Otomatik Güncelleme**: Yeni sürüm yayınlandığında kurulu tüm bilgisayarlar tek tıkla güncellenir.

---

## Kurulum (Son Kullanıcı)

1. Sağ taraftaki **[Releases](../../releases/latest)** bölümünden **`KontrolPanel_Setup.exe`** dosyasını indirin.
2. Kurulum sihirbazını çalıştırın (Repair / Onar ve Uninstall / Kaldır desteği yerleşiktir).

> **Windows SmartScreen / Akıllı Uygulama Denetimi (Kod 4551) Hakkında:**
> - Bu yazılım **%100 açık kaynaklı ve ücretsizdir** (tüm C# kaynak kodlarını bu repoda tek tek inceleyebilir veya kendi bilgisayarınızda `build.ps1` ile derleyebilirsiniz).
> - Henüz ücretli ticari Kod İmzalama Sertifikası (Code Signing) alınmadığı için Windows SmartScreen çıkabilir (**"Ek bilgi → Yine de çalıştır"** diyebilirsiniz).
> - **Windows 11 "Akıllı Uygulama Denetimi (Smart App Control)" = Açık** olan sistemlerde Microsoft imzasız tüm `.exe` dosyalarını `kod 4551` ile engeller — bu bir virüs uyarısı değil, dijital imza kontrolüdür.

---

## Kaynak Koddan Derleme (Geliştiriciler)

Gereksinimler: Windows 10/11 x64, .NET Framework 4.7.2 (Windows'ta yerleşik) ve opsiyonel olarak Inno Setup 6.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Çıktılar otomatik olarak `dist\KontrolPanel.exe` ve `dist\KontrolPanel_Setup.exe` olarak oluşturulur.

---

## Lisans

Bu proje **MIT Lisansı** ile açık kaynak olarak paylaşılmaktadır. İstediğiniz gibi inceleyebilir, geliştirebilir ve katkıda bulunabilirsiniz.
