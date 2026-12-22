using System;
using System.Collections.Generic;

namespace SistemMonitoru
{
    internal class WinShortcutItem
    {
        public string Category;
        public string Keys;
        public string Description;
    }

    internal static class WindowsShortcutsLibrary
    {
        public static readonly List<WinShortcutItem> All = BuildAll();

        private static List<WinShortcutItem> BuildAll()
        {
            List<WinShortcutItem> list = new List<WinShortcutItem>();
            Action<string, string, string> add = (cat, k, desc) =>
                list.Add(new WinShortcutItem { Category = cat, Keys = k, Description = desc });

            // 1) Genel & Temel
            add("Genel", "Ctrl + C", "Seçili metni, dosyayı veya öğeyi kopyalar");
            add("Genel", "Ctrl + X", "Seçili öğeyi keser (taşımak için)");
            add("Genel", "Ctrl + V", "Kopyalanan veya kesilen öğeyi yapıştırır");
            add("Genel", "Ctrl + Shift + V", "Metni biçimlendirmesiz (düz metin) olarak yapıştırır");
            add("Genel", "Win + V", "Windows Pano Geçmişini açar (önceki kopyalar)");
            add("Genel", "Ctrl + Z", "Son yapılan işlemi geri alır");
            add("Genel", "Ctrl + Y", "Geri alınan işlemi ileri alır (yineler)");
            add("Genel", "Ctrl + A", "Sayfadaki veya klasördeki tüm öğeleri seçer");
            add("Genel", "Ctrl + S", "Açık belgeyi veya dosyayı kaydeder");
            add("Genel", "Ctrl + F", "Açık uygulama veya sayfada arama kutusunu açar");
            add("Genel", "Ctrl + P", "Yazdırma penceresini açar");
            add("Genel", "Delete", "Seçili öğeyi Geri Dönüşüm Kutusuna taşır");
            add("Genel", "Shift + Delete", "Seçili öğeyi Geri Dönüşüm Kutusuna atmadan KALICI siler");
            add("Genel", "F2", "Seçili dosya veya klasörü yeniden adlandırır");
            add("Genel", "F5 / Ctrl + R", "Aktif pencereyi veya sayfayı yeniler");
            add("Genel", "Alt + F4", "Aktif uygulamayı veya pencereyi kapatır");
            add("Genel", "Alt + Enter", "Seçili dosya/klasörün Özellikler penceresini açar");

            // 2) Pencere & Masaüstü Yönetimi
            add("Pencere", "Alt + Tab", "Açık uygulamalar arasında hızlı geçiş yapar");
            add("Pencere", "Win + Tab", "Görev Görünümü (tüm açık pencereler & sanal masaüstleri)");
            add("Pencere", "Win + D", "Masaüstünü anında gösterir / pencereleri geri getirir");
            add("Pencere", "Win + M", "Tüm açık pencereleri simge durumuna küçültür");
            add("Pencere", "Win + Shift + M", "Küçültülen tüm pencereleri geri yükler");
            add("Pencere", "Win + Home", "Aktif pencere dışındaki tüm pencereleri küçültür");
            add("Pencere", "Win + Sol / Sağ Ok", "Aktif pencereyi ekranın soluna veya sağına yaslar");
            add("Pencere", "Win + Yukarı Ok", "Aktif pencereyi tam ekran (ekranı kapla) yapar");
            add("Pencere", "Win + Aşağı Ok", "Tam ekran pencereyi küçültür veya simge durumuna alır");
            add("Pencere", "Win + Shift + Sol/Sağ", "Aktif pencereyi diğer monitöre taşır (çoklu ekran)");
            add("Pencere", "Win + Z", "Windows 11 Snap Layouts (ekran bölme düzenleri) açar");
            add("Pencere", "Win + Ctrl + D", "Yeni bir sanal masaüstü oluşturur");
            add("Pencere", "Win + Ctrl + Sol/Sağ", "Sanal masaüstleri arasında geçiş yapar");
            add("Pencere", "Win + Ctrl + F4", "Aktif sanal masaüstünü kapatır");
            add("Pencere", "Win + 1..9", "Görev çubuğundaki 1-9 sırasındaki uygulamayı açar/odaklar");
            add("Pencere", "Win + T", "Görev çubuğundaki uygulamalar arasında gezinir");

            // 3) Ekran, SS & Oyun Kaydı
            add("Ekran & Oyun", "Win + Shift + S", "Windows Ekran Alıntısı Aracı (bölge/pencere SS al)");
            add("Ekran & Oyun", "PrintScreen (PrtSc)", "Tüm ekranın görüntüsünü panoya kopyalar");
            add("Ekran & Oyun", "Win + PrintScreen", "Tam ekran SS alıp Resimler > Ekran Görüntüleri'ne kaydeder");
            add("Ekran & Oyun", "Alt + PrintScreen", "Sadece aktif pencerenin ekran görüntüsünü panoya alır");
            add("Ekran & Oyun", "Win + G", "Xbox Game Bar (oyun içi performans ve kayıt paneli) açar");
            add("Ekran & Oyun", "Win + Alt + R", "Xbox Game Bar ile canlı video kaydı başlatır/durdurur");
            add("Ekran & Oyun", "Win + Alt + G", "Xbox Game Bar ile son 30 saniyeyi kaydeder");
            add("Ekran & Oyun", "Win + Alt + PrintScreen", "Oyundayken anında tam ekran görüntüsü kaydeder");
            add("Ekran & Oyun", "Win + Alt + B", "HDR (High Dynamic Range) modunu anında açar/kapatır");
            add("Ekran & Oyun", "Win + P", "Çoklu monitör / yansıtma modunu seçer (Uzat / Yinele)");
            add("Ekran & Oyun", "Win + Ctrl + Shift + B", "Ekran kartı (GPU) sürücüsünü anında yeniden başlatır (donmada hayat kurtarır!)");

            // 4) Sistem & Yönetici
            add("Sistem", "Ctrl + Shift + Esc", "Görev Yöneticisini (Task Manager) doğrudan açar");
            add("Sistem", "Ctrl + Alt + Delete", "Windows Güvenlik ekranını (Kilitle / Görev Yöneticisi / Çıkış) açar");
            add("Sistem", "Win + L", "Bilgisayarı anında kilitler (Kilit Ekranı)");
            add("Sistem", "Win + X", "Gizli Hızlı Bağlantı Menüsü (Aygıt Yöneticisi, Disk, Terminal, Kapat)");
            add("Sistem", "Win + I", "Windows Ayarlar uygulamasını açar");
            add("Sistem", "Win + R", "Çalıştır (Run) komut penceresini açar");
            add("Sistem", "Win + E", "Dosya Gezgini'ni (Bu Bilgisayar) açar");
            add("Sistem", "Win + S", "Windows Arama çubuğunu açar");
            add("Sistem", "Win + A", "Hızlı Ayarlar (Wi-Fi, Bluetooth, Ses, Parlaklık) panelini açar");
            add("Sistem", "Win + N", "Bildirim Merkezi ve Takvimi açar");
            add("Sistem", "Win + K", "Kablosuz ekran / ses cihazlarına bağlan (Yayınla)");
            add("Sistem", "Win + Pause/Break", "Sistem Özellikleri (Hakkında) sayfasını açar");
            add("Sistem", "Win + W", "Windows Araç Takımları (Widgets) panelini açar");

            // 5) Dosya Gezgini
            add("Dosya Gezgini", "Ctrl + Shift + N", "Bulunduğun konumda anında yeni klasör oluşturur");
            add("Dosya Gezgini", "Alt + Sol / Sağ Ok", "Klasör geçmişinde Geri veya İleri gider");
            add("Dosya Gezgini", "Alt + Yukarı Ok", "Bir üst klasöre çıkar");
            add("Dosya Gezgini", "Ctrl + L / Alt + D", "Dosya Gezgini adres çubuğunu seçer");
            add("Dosya Gezgini", "Ctrl + T", "Dosya Gezgini'nde yeni sekme açar (Win 11)");
            add("Dosya Gezgini", "Ctrl + W", "Aktif Dosya Gezgini sekmesini kapatır");
            add("Dosya Gezgini", "Ctrl + N", "Yeni bir Dosya Gezgini penceresi açar");
            add("Dosya Gezgini", "Alt + P", "Önizleme bölmesini açar/kapatır");
            add("Dosya Gezgini", "Ctrl + Mouse Tekerlek", "Dosya ve klasör simge boyutlarını büyütür/küçültür");
            add("Dosya Gezgini", "F11", "Dosya Gezgini veya tarayıcıyı tam ekran yapar");

            // 6) Metin, Emoji & Erişilebilirlik
            add("Metin & Emoji", "Win + . (Nokta)", "Emoji, GIF ve sembol (™ € ° →) panelini açar");
            add("Metin & Emoji", "Win + H", "Sesle Yazma (Mikrofon dikte) özelliğini başlatır");
            add("Metin & Emoji", "Win + Space", "Klavye dili / düzeni (TR-Q / EN-US) değiştirir");
            add("Metin & Emoji", "Ctrl + Sol / Sağ Ok", "İmleci kelime kelime sola veya sağa atlatır");
            add("Metin & Emoji", "Ctrl + Shift + Sol/Sağ", "Kelime kelime metin seçer");
            add("Metin & Emoji", "Ctrl + Backspace", "İmlecin solundaki tüm kelimeyi tek seferde siler");
            add("Metin & Emoji", "Home / End", "İmleci satır başına veya satır sonuna götürür");
            add("Metin & Emoji", "Ctrl + Home / End", "İmleci belgenin en başına veya en sonuna götürür");
            add("Metin & Emoji", "Win + (+) / (-)", "Büyüteç (ekran yakınlaştırma / uzaklaştırma)");
            add("Metin & Emoji", "Win + Esc", "Büyüteçten çıkar");
            add("Metin & Emoji", "Win + Ctrl + C", "Renk filtrelerini açar/kapatır (etkinse)");

            // 7) Tarayıcı Kısayolları (Chrome / Edge / Brave / Firefox)
            add("Tarayıcı", "Ctrl + T", "Yeni sekme açar");
            add("Tarayıcı", "Ctrl + W", "Aktif sekmeyi kapatır");
            add("Tarayıcı", "Ctrl + Shift + T", "Yanlışlıkla kapattığın son sekmeyi geri açar!");
            add("Tarayıcı", "Ctrl + Shift + N", "Gizli (Incognito) pencere açar");
            add("Tarayıcı", "Ctrl + Tab", "Sonraki sekmeye geçer");
            add("Tarayıcı", "Ctrl + Shift + Tab", "Önceki sekmeye geçer");
            add("Tarayıcı", "Ctrl + J", "İndirilenler sayfasını açar");
            add("Tarayıcı", "Ctrl + H", "Tarama geçmişini açar");
            add("Tarayıcı", "Ctrl + D", "Aktif siteyi yer imlerine ekler");
            add("Tarayıcı", "Ctrl + Shift + Delete", "Tarama verilerini / çerezleri temizleme ekranını açar");
            add("Tarayıcı", "Ctrl + (+) / (-) / 0", "Sayfayı yakınlaştırır, uzaklaştırır veya %100'e sıfırlar");
            add("Tarayıcı", "F12", "Geliştirici Araçlarını (DevTools) açar");

            return list;
        }
    }
}
