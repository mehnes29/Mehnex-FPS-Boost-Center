using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace SistemMonitoru
{
    public class LangInfo
    {
        public string Code;
        public string DisplayName;
        public LangInfo(string code, string displayName) { Code = code; DisplayName = displayName; }
        public override string ToString() { return DisplayName; }
    }

    public static class Localization
    {
        public static readonly LangInfo[] SupportedLanguages = new LangInfo[]
        {
            new LangInfo("tr", "🇹🇷 Türkçe"),
            new LangInfo("en", "🇬🇧 English"),
            new LangInfo("de", "🇩🇪 Deutsch"),
            new LangInfo("fr", "🇫🇷 Français"),
            new LangInfo("es", "🇪🇸 Español"),
            new LangInfo("ru", "🇷🇺 Русский"),
            new LangInfo("pt", "🇵🇹 Português"),
            new LangInfo("it", "🇮🇹 Italiano"),
            new LangInfo("pl", "🇵🇱 Polski"),
            new LangInfo("uk", "🇺🇦 Українська"),
            new LangInfo("nl", "🇳🇱 Nederlands"),
            new LangInfo("ja", "🇯🇵 日本語"),
            new LangInfo("ko", "🇰🇷 한국어"),
            new LangInfo("zh", "🇨🇳 中文 (简体)"),
            new LangInfo("ar", "🇸🇦 العربية"),
            new LangInfo("az", "🇦🇿 Azərbaycan")
        };

        public static string CurrentLang = "tr";

        private static readonly ConditionalWeakTable<DependencyObject, string> OriginalTextMap = new ConditionalWeakTable<DependencyObject, string>();

        private static string LangFilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MehnexFPSBoostCenter");
                try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
                return Path.Combine(dir, "language.txt");
            }
        }

        public static string NormalizeCode(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "en";
            string s = raw.Trim().ToLowerInvariant();
            if (s.StartsWith("turk") || s == "tr") return "tr";
            if (s.StartsWith("eng") || s == "en") return "en";
            if (s.StartsWith("ger") || s.StartsWith("deu") || s == "de") return "de";
            if (s.StartsWith("fre") || s.StartsWith("fra") || s == "fr") return "fr";
            if (s.StartsWith("spa") || s.StartsWith("esp") || s == "es") return "es";
            if (s.StartsWith("rus") || s == "ru") return "ru";
            if (s.StartsWith("por") || s.StartsWith("bra") || s == "pt") return "pt";
            if (s.StartsWith("ita") || s == "it") return "it";
            if (s.StartsWith("pol") || s == "pl") return "pl";
            if (s.StartsWith("ukr") || s == "uk") return "uk";
            if (s.StartsWith("dut") || s.StartsWith("ned") || s == "nl") return "nl";
            if (s.StartsWith("jap") || s == "ja") return "ja";
            if (s.StartsWith("kor") || s == "ko") return "ko";
            if (s.StartsWith("chi") || s.StartsWith("zh")) return "zh";
            if (s.StartsWith("ara") || s == "ar") return "ar";
            if (s.StartsWith("aze") || s == "az") return "az";
            return "en";
        }

        public static void LoadSavedLanguage()
        {
            try
            {
                if (File.Exists(LangFilePath))
                {
                    string txt = File.ReadAllText(LangFilePath, Encoding.UTF8).Trim();
                    if (!string.IsNullOrEmpty(txt))
                    {
                        CurrentLang = NormalizeCode(txt);
                        return;
                    }
                }
            }
            catch { }

            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\MehnexFPSBoostCenter"))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue("Language");
                        if (v != null && !string.IsNullOrEmpty(v.ToString()))
                        {
                            CurrentLang = NormalizeCode(v.ToString());
                            SaveLanguage(CurrentLang);
                            return;
                        }
                    }
                }
            }
            catch { }

            try
            {
                string ui = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                CurrentLang = NormalizeCode(ui);
            }
            catch { CurrentLang = "tr"; }
        }

        public static void SaveLanguage(string code)
        {
            CurrentLang = NormalizeCode(code);
            try { File.WriteAllText(LangFilePath, CurrentLang, Encoding.UTF8); } catch { }
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(@"Software\MehnexFPSBoostCenter"))
                {
                    if (rk != null) rk.SetValue("Language", CurrentLang);
                }
            }
            catch { }
        }

        public static int GetCurrentLangIndex()
        {
            for (int i = 0; i < SupportedLanguages.Length; i++)
                if (SupportedLanguages[i].Code == CurrentLang) return i;
            return 0;
        }

        // ==================== SIDEBAR SECTION TITLES (4) ====================
        private static readonly Dictionary<string, string[]> SectionTitlesMap = new Dictionary<string, string[]>
        {
            { "tr", new[] { "GENEL", "OYUN & PERFORMANS", "ÇEVRE BİRİMLERİ", "ARAÇLAR & SİSTEM" } },
            { "en", new[] { "GENERAL", "GAMING & PERFORMANCE", "PERIPHERALS", "TOOLS & SYSTEM" } },
            { "de", new[] { "ALLGEMEIN", "GAMING & LEISTUNG", "PERIPHERIE", "WERKZEUGE & SYSTEM" } },
            { "fr", new[] { "GÉNÉRAL", "JEU & PERFORMANCE", "PÉRIPHÉRIQUES", "OUTILS & SYSTÈME" } },
            { "es", new[] { "GENERAL", "JUEGOS Y RENDIMIENTO", "PERIFÉRICOS", "HERRAMIENTAS Y SISTEMA" } },
            { "ru", new[] { "ОБЩЕЕ", "ИГРЫ И ПРОИЗВОД.", "ПЕРИФЕРИЯ", "ИНСТРУМЕНТЫ" } },
            { "pt", new[] { "GERAL", "JOGOS & DESEMPENHO", "PERIFÉRICOS", "FERRAMENTAS & SISTEMA" } },
            { "it", new[] { "GENERALE", "GAMING & PRESTAZIONI", "PERIFERICHE", "STRUMENTI & SISTEMA" } },
            { "pl", new[] { "OGÓLNE", "GRY I WYDAJNOŚĆ", "PERYFERIA", "NARZĘDZIA I SYSTEM" } },
            { "uk", new[] { "ЗАГАЛЬНЕ", "ІГРИ ТА ПРОДУКТ.", "ПЕРИФЕРІЯ", "ІНСТРУМЕНТИ" } },
            { "nl", new[] { "ALGEMEEN", "GAMING & PRESTATIES", "RANDAPPARATUUR", "TOOLS & SYSTEEM" } },
            { "ja", new[] { "一般", "ゲーム・パフォーマンス", "周辺機器", "ツール・システム" } },
            { "ko", new[] { "일반", "게임 및 성능", "주변기기", "도구 및 시스템" } },
            { "zh", new[] { "常规", "游戏与性能", "外设控制", "工具与系统" } },
            { "ar", new[] { "عام", "الألعاب والأداء", "الملحقات", "الأدوات والنظام" } },
            { "az", new[] { "ÜMUMİ", "OYUN & PERFORMANS", "PERİFERİYA", "ALƏTLƏR & SİSTEM" } }
        };

        public static string GetSectionTitle(int idx)
        {
            string[] arr;
            if (!SectionTitlesMap.TryGetValue(CurrentLang, out arr)) arr = SectionTitlesMap["en"];
            return (idx >= 0 && idx < arr.Length) ? arr[idx] : "";
        }

        // ==================== 21 SHORT PAGE NAMES (SIDEBAR) ====================
        private static readonly Dictionary<string, string[]> ShortNamesMap = new Dictionary<string, string[]>
        {
            { "tr", new[] {
                "Isı & Sensörler", "Fan Kontrolü", "Tüm Cihazlar",
                "Klavye & RGB", "Mouse & Tepki", "Kulaklık & Ses",
                "Sürücüler", "Oyun & Ping", "Donanım Özeti",
                "Günlük Araçlar", "Ağ & Disk", "RAM Temizleyici",
                "Ekran Kaydı & SS", "FPS Göstergesi",
                "Hızlandırma", "BIOS & Temizlik", "Tema & Görünüm",
                "CPU & GPU Pro", "Uygulama Sınırla", "Windows Kısayolları", "Hata Bildir", "Ayarlar"
            }},
            { "en", new[] {
                "Temps & Sensors", "Fan Control", "All Devices",
                "Keyboard & RGB", "Mouse & Latency", "Audio & EQ",
                "Driver Center", "Gaming & Ping", "Hardware Specs",
                "Daily Tools", "Network & Disk", "RAM Cleaner",
                "Recorder & Replay", "FPS Overlay HUD",
                "FPS Boost Center", "BIOS & Cleanup", "Themes & UI",
                "CPU & GPU Pro", "App Limiter", "Windows Shortcuts", "Report Bug", "Settings"
            }},
            { "de", new[] {
                "Sensoren & Temp.", "Lüftersteuerung", "Alle Geräte",
                "Tastatur & RGB", "Maus & Latenz", "Audio & EQ",
                "Treiber-Center", "Gaming & Ping", "Hardware-Info",
                "Alltags-Tools", "Netzwerk & Disk", "RAM-Reiniger",
                "Aufnahme & Replay", "FPS-Overlay HUD",
                "FPS-Boost-Center", "BIOS & Reinigung", "Themes & Design",
                "CPU & GPU Pro", "App-Begrenzer", "Windows-Shortcuts", "Fehler melden", "Einstellungen"
            }},
            { "fr", new[] {
                "Temp. & Capteurs", "Ventilateurs", "Appareils",
                "Clavier & RGB", "Souris & Latence", "Audio & EQ",
                "Pilotes", "Jeux & Ping", "Matériel (Specs)",
                "Outils Quotidiens", "Réseau & Disque", "Nettoyeur RAM",
                "Capture & Replay", "Compteur FPS HUD",
                "Boost FPS", "BIOS & Nettoyage", "Thèmes & UI",
                "CPU & GPU Pro", "Limiteur d'Apps", "Raccourcis Win", "Signaler un Bug", "Paramètres"
            }},
            { "es", new[] {
                "Temp. y Sensores", "Control de Fans", "Dispositivos",
                "Teclado y RGB", "Ratón y Latencia", "Audio y EQ",
                "Controladores", "Juegos y Ping", "Hardware Info",
                "Herramientas", "Red y Disco", "Limpiador RAM",
                "Grabador y Replay", "HUD de FPS",
                "Centro FPS Boost", "BIOS y Limpieza", "Temas y Diseño",
                "CPU & GPU Pro", "Limitar Apps", "Atajos Windows", "Reportar Error", "Ajustes"
            }},
            { "ru", new[] {
                "Датчики и Темп.", "Вентиляторы", "Устройства",
                "Клавиатура и RGB", "Мышь и Отклик", "Звук и EQ",
                "Драйверы", "Игры и Пинг", "Оборудование",
                "Утилиты", "Сеть и Диск", "Очистка ОЗУ",
                "Запись и Повтор", "FPS Оверлей HUD",
                "Ускорение FPS", "BIOS и Очистка", "Темы и Дизайн",
                "CPU & GPU Pro", "Лимит Программ", "Горячие клавиши", "Сообщить об ошибке", "Настройки"
            }},
            { "pt", new[] {
                "Temp. & Sensores", "Controle de Fans", "Dispositivos",
                "Teclado & RGB", "Mouse & Latência", "Áudio & EQ",
                "Drivers", "Jogos & Ping", "Hardware",
                "Ferramentas", "Rede & Disco", "Limpador RAM",
                "Gravação & Replay", "HUD de FPS",
                "FPS Boost Center", "BIOS & Limpeza", "Temas & Visual",
                "CPU & GPU Pro", "Limitar Apps", "Atalhos Windows", "Reportar Bug", "Configurações"
            }},
            { "it", new[] {
                "Temp. & Sensori", "Controllo Ventole", "Dispositivi",
                "Tastiera & RGB", "Mouse & Latenza", "Audio & EQ",
                "Driver", "Gaming & Ping", "Specifiche HW",
                "Strumenti Utili", "Rete & Disco", "Pulizia RAM",
                "Registra & Replay", "FPS Overlay HUD",
                "FPS Boost Center", "BIOS & Pulizia", "Temi & Aspetto",
                "CPU & GPU Pro", "Limita App", "Scorciatoie Win", "Segnala Bug", "Impostazioni"
            }},
            { "pl", new[] {
                "Temp. i Czujniki", "Wentylatory", "Urządzenia",
                "Klawiatura i RGB", "Mysz i Opóźnienia", "Audio i EQ",
                "Sterowniki", "Gry i Ping", "Sprzęt (Specs)",
                "Narzędzia", "Sieć i Dysk", "Czyszczenie RAM",
                "Nagrywanie", "Licznik FPS HUD",
                "Centrum FPS Boost", "BIOS i Czyszczenie", "Motywy i UI",
                "CPU & GPU Pro", "Limit Aplikacji", "Skróty Windows", "Zgłoś Błąd", "Ustawienia"
            }},
            { "uk", new[] {
                "Датчики й Темп.", "Вентилятори", "Пристрої",
                "Клавіатура й RGB", "Миша й Відгук", "Звук і EQ",
                "Драйвери", "Ігри та Пінг", "Обладнання",
                "Утиліти", "Мережа й Диск", "Очищення ОЗП",
                "Запис і Повтор", "FPS Оверлей HUD",
                "Прискорення FPS", "BIOS і Очищення", "Теми й Дизайн",
                "CPU & GPU Pro", "Ліміт Програм", "Гарячі клавіші", "Повідомити про баг", "Налаштування"
            }},
            { "nl", new[] {
                "Temp. & Sensoren", "Ventilatoren", "Apparaten",
                "Toetsenbord & RGB", "Muis & Latentie", "Audio & EQ",
                "Stuurprogramma's", "Gaming & Ping", "Hardware Info",
                "Dagelijkse Tools", "Netwerk & Schijf", "RAM Opschoner",
                "Opname & Replay", "FPS Overlay HUD",
                "FPS Boost Center", "BIOS & Opschonen", "Thema's & UI",
                "CPU & GPU Pro", "App Begrenzer", "Win Sneltoetsen", "Bug Melden", "Instellingen"
            }},
            { "ja", new[] {
                "温度・センサー", "ファン制御", "接続デバイス",
                "キーボード & RGB", "マウス・応答速度", "オーディオ & EQ",
                "ドライバー", "ゲーム & Ping", "ハードウェア詳細",
                "便利ツール", "ネットワーク・ディスク", "RAM クリーナー",
                "録画 & リプレイ", "FPS HUD 表示",
                "FPS ブースト", "BIOS & クリーン", "テーマ・外観",
                "CPU & GPU Pro", "アプリ制限", "ショートカット一覧", "バグ報告", "設定"
            }},
            { "ko", new[] {
                "온도 및 센서", "팬 제어", "연결된 장치",
                "키보드 & RGB", "마우스 및 반응속도", "오디오 & EQ",
                "드라이버 센터", "게임 & 핑 최적화", "하드웨어 정보",
                "편의 도구", "네트워크 및 디스크", "RAM 클리너",
                "화면 녹화 & 리플레이", "FPS 오버레이 HUD",
                "FPS 부스트 센터", "BIOS 및 정리", "테마 및 UI",
                "CPU & GPU Pro", "앱 리소스 제한", "윈도우 단축키", "버그 신고", "설정"
            }},
            { "zh", new[] {
                "温度与传感器", "风扇控制", "所有设备",
                "键盘与 RGB", "鼠标与延迟", "音频与均衡器",
                "驱动中心", "游戏与延迟优化", "硬件配置",
                "日常工具", "网络与磁盘", "内存清理",
                "录屏与回放", "FPS 监控 HUD",
                "FPS 加速中心", "BIOS 与清理", "主题与外观",
                "CPU & GPU Pro", "应用资源限制", "Windows 快捷键", "反馈问题", "设置"
            }},
            { "ar", new[] {
                "الحرارة والمستشعرات", "التحكم بالمراوح", "جميع الأجهزة",
                "لوحة المفاتيح وRGB", "الفأرة والاستجابة", "الصوت وEQ",
                "التعريفات", "الألعاب والبينج", "مواصفات الجهاز",
                "أدوات يومية", "الشبكة والقرص", "تنظيف الرام",
                "التسجيل والإعادة", "عداد FPS HUD",
                "مركز تسريع FPS", "BIOS والتنظيف", "المظاهر والواجهة",
                "CPU & GPU Pro", "تحديد البرامج", "اختصارات ويندوز", "الإبلاغ عن خطأ", "الإعدادات"
            }},
            { "az", new[] {
                "İstilik & Sensorlar", "Fan İdarəetməsi", "Bütün Cihazlar",
                "Klaviatura & RGB", "Siçan & Gecikmə", "Qulaqlıq & Səs",
                "Sürücülər", "Oyun & Ping", "Avadanlıq Xülasəsi",
                "Gündəlik Alətlər", "Şəbəkə & Disk", "RAM Təmizləyici",
                "Ekran Qeydi & SS", "FPS Göstəricisi",
                "Sürətləndirmə", "BIOS & Təmizlik", "Tema & Görünüş",
                "CPU & GPU Pro", "Tətbiq Limiti", "Windows Qısayolları", "Xəta Bildir", "Ayarlar"
            }}
        };

        public static string GetShortPageName(int pid)
        {
            if (pid == 22) return "Frame Gen";
            if (pid == 23) return CurrentLang == "tr" ? "Pro FPS Kasası" : "Pro FPS Vault";
            string[] arr;
            if (!ShortNamesMap.TryGetValue(CurrentLang, out arr)) arr = ShortNamesMap["en"];
            return (pid >= 0 && pid < arr.Length) ? arr[pid] : "";
        }

        // ==================== 21 PAGE TITLES & SUBTITLES (EN + TR + AUTO-FALLBACK) ====================
        private static readonly string[] PageTitlesEn = {
            "Temperatures & Sensors", "Fan Control Center", "All Devices & Monitors",
            "Keyboard & Universal RGB", "Mouse & Latency Meter", "Headset, Mic & Gaming EQ",
            "Driver & Runtime Center", "Gaming & Zero-PL Ping Optimizer", "Hardware Summary (CPU-Z / GPU-Z)",
            "Daily Utility Tools", "Live Network & Disk", "Kernel RAM Cleaner",
            "Screen Recorder, Screenshot & 20m Replay", "In-Game FPS Overlay (DXGI HUD)",
            "Mehnex FPS Boost Center", "BIOS, Security & Deep Cleanup",
            "Theme & UI Customization Studio", "Universal CPU & GPU Pro Center",
            "Per-App Resource Limiter", "Windows 10/11 Shortcuts Guide",
            "Bug Report, Crash & FPS Drop Tracker",
            "Application Settings & Preferences",
            "Frame Generation & Upscaler Studio",
            "Pro FPS Vault, Anti-Cheat & Post-Format Studio"
        };

        private static readonly string[] PageSubsEn = {
            "Real-time CPU cores, GPU VRAM/HotSpot, RAM, motherboard and NVMe/SSD temperatures",
            "Zero-latency control for CPU, case, exhaust and GPU fans with 30% safety floor",
            "Connected monitors real refresh rates, resolutions and wireless battery levels",
            "Keyboard latency test, 4-zone universal RGB hub and OpenRGB integration",
            "True mouse Hz/ms response meter, battery status and precision sensor settings",
            "All headsets and microphones, 24+ pro gaming EQ profiles and custom EQ presets",
            "Scan missing or outdated drivers, Windows Update drivers and gaming runtimes",
            "Auto game detection, zero packet-loss ping/jitter tuning, DNS benchmark and low-latency mode",
            "CPU, GPU, motherboard, BIOS, Secure Boot, TPM 2.0 and real SMBus RAM SPD IC/Die info",
            "Keep screen awake, shutdown timer, smart clipboard, color picker and quick notes",
            "Live download/upload speeds, top RAM consumers and large file finder",
            "Safe Standby-only kernel RAM purge without evicting active game textures",
            "Instant screenshot, live MP4 recording, rolling 20-minute replay buffer and custom hotkeys",
            "Zero-injection DXGI ETW in-game FPS & telemetry overlay — 21 toggles, resize, color & drag-lock",
            "One-click system boost, live telemetry gauges, system score and lag diagnostics",
            "Secure Boot/TPM status, Fast Startup lock, deep cache cleaner and post-format setup",
            "16 built-in dark/light themes, animated RGB window border and custom theme builder",
            "AMD Ryzen X3D (Single/Dual CCD) auto detection, VBS toggle and CCD0 game affinity",
            "Limit RAM, CPU, Network and GPU usage of background apps like Chrome and Discord",
            "Search and learn 90+ Windows 10/11 and browser keyboard shortcuts by category",
            "Inspect crash and FPS drop logs, send 1-click bug reports directly to the developer",
            "Startup auto-launch, system tray behavior, polling speed, auto-updates, backup and reset"
        };

        public static string GetPageTitle(int pid, string trFallback)
        {
            if (CurrentLang == "tr") return trFallback;
            if (CurrentLang == "en") return (pid >= 0 && pid < PageTitlesEn.Length) ? PageTitlesEn[pid] : trFallback;
            // For other languages, use localized ShortPageName as crisp title!
            string loc = GetShortPageName(pid);
            return !string.IsNullOrEmpty(loc) ? loc : trFallback;
        }

        public static string GetPageSub(int pid, string trFallback)
        {
            if (CurrentLang == "tr") return trFallback;
            return (pid >= 0 && pid < PageSubsEn.Length) ? PageSubsEn[pid] : trFallback;
        }

        // ==================== LOCALIZED ROTATING SLOGANS ====================
        private static readonly Dictionary<string, string[]> SlogansMap = new Dictionary<string, string[]>
        {
            { "tr", new[] {
                "Windows'un zincirlerini kır. Donanımının gerçek gücüne hükmet.",
                "Hantallığı sil. Saf hız, sıfır gecikme, tam kontrol.",
                "Windows seni yavaşlatmasın — makineni uykudan uyandır.",
                "Arka plan gürültüsünü sustur. Sadece saf performans kalsın.",
                "Hantallıktan kurtul. Sisteme hükmet."
            }},
            { "en", new[] {
                "Break free from Windows bloat. Unleash your hardware's true power.",
                "Erase the sluggishness. Pure speed, zero latency, total control.",
                "Don't let Windows slow you down — wake the beast inside.",
                "Silence the background noise. Pure FPS performance remains."
            }},
            { "de", new[] {
                "Befreie dich von Windows-Ballast. Entfessle volle Hardware-Power.",
                "Null Latenz, maximale FPS, volle Kontrolle über dein System."
            }},
            { "fr", new[] {
                "Libérez-vous de la lourdeur de Windows. Libérez votre matériel.",
                "Vitesse pure, latence zéro, contrôle total."
            }},
            { "es", new[] {
                "Rompe las cadenas de Windows. Libera el poder real de tu hardware.",
                "Velocidad pura, cero latencia, control total."
            }},
            { "ru", new[] {
                "Сбрось оковы Windows. Раскрой истинную мощь своего железа.",
                "Чистая скорость, нулевая задержка, полный контроль."
            }},
            { "pt", new[] {
                "Quebre as correntes do Windows. Libere o verdadeiro poder do seu PC.",
                "Velocidade pura, zero latência, controle total."
            }},
            { "it", new[] {
                "Spezza le catene di Windows. Scatena la vera potenza del tuo hardware.",
                "Velocità pura, latenza zero, controllo totale."
            }},
            { "pl", new[] {
                "Zerwij kajdany Windowsa. Uwolnij prawdziwą moc swojego sprzętu.",
                "Czysta prędkość, zero opóźnień, pełna kontrola."
            }},
            { "uk", new[] {
                "Скинь кайдани Windows. Розкрий справжню потужність свого ПК.",
                "Чиста швидкість, нульова затримка, повний контроль."
            }},
            { "nl", new[] {
                "Breek los van Windows-bloat. Ontketen de echte kracht van je PC.",
                "Pure snelheid, nul vertraging, volledige controle."
            }},
            { "ja", new[] {
                "Windowsの重さを解き放ち、ハードウェア本来の力を引き出せ。",
                "純粋なスピード、ゼロ遅延、完全なコントロール。"
            }},
            { "ko", new[] {
                "윈도우의 무거움을 벗어던지고 하드웨어의 진짜 힘을 깨우세요.",
                "순수한 속도, 제로 지연, 완벽한 제어."
            }},
            { "zh", new[] {
                "打破 Windows 臃肿枷锁，释放硬件真正实力。",
                "纯粹速度，零延迟，全面掌控。"
            }},
            { "ar", new[] {
                "اكسر قيود ويندوز وأطلق القوة الحقيقية لجهازك.",
                "سرعة خالصة، تأخير صفري، تحكم كامل."
            }},
            { "az", new[] {
                "Windows-un zəncirlərini qır. Avadanlığının əsl gücünə hökm et.",
                "Saf sürət, sıfır gecikmə, tam nəzarət."
            }}
        };

        public static string[] GetSlogans()
        {
            string[] arr;
            if (SlogansMap.TryGetValue(CurrentLang, out arr)) return arr;
            return SlogansMap["en"];
        }

        // ==================== CORE UI LABELS (ALL 16 LANGUAGES) ====================
        private static readonly Dictionary<string, Dictionary<string, string>> CoreLabels = new Dictionary<string, Dictionary<string, string>>
        {
            { "search", new Dictionary<string, string> {
                {"tr","🔍 Menüde ara..."},{"en","🔍 Search menu..."},{"de","🔍 Menü suchen..."},{"fr","🔍 Rechercher..."},
                {"es","🔍 Buscar menú..."},{"ru","🔍 Поиск меню..."},{"pt","🔍 Pesquisar..."},{"it","🔍 Cerca menu..."},
                {"pl","🔍 Szukaj..."},{"uk","🔍 Пошук меню..."},{"nl","🔍 Zoek menu..."},{"ja","🔍 メニュー検索..."},
                {"ko","🔍 메뉴 검색..."},{"zh","🔍 搜索菜单..."},{"ar","🔍 بحث في القائمة..."},{"az","🔍 Menyuda axtar..."}
            }},
            { "theme_hdr", new Dictionary<string, string> {
                {"tr","TEMA (KARANLIK / AYDINLIK)"},{"en","THEME (DARK / LIGHT)"},{"de","THEMA (DUNKEL / HELL)"},{"fr","THÈME (SOMBRE / CLAIR)"},
                {"es","TEMA (OSCURO / CLARO)"},{"ru","ТЕМА (ТЁМНАЯ / СВЕТЛАЯ)"},{"pt","TEMA (ESCURO / CLARO)"},{"it","TEMA (SCURO / CHIARO)"},
                {"pl","MOTYW (CIEMNY / JASNY)"},{"uk","ТЕМА (ТЕМНА / СВІТЛА)"},{"nl","THEMA (DONKER / LICHT)"},{"ja","テーマ (ダーク / ライト)"},
                {"ko","테마 (다크 / 라이트)"},{"zh","主题 (深色 / 浅色)"},{"ar","المظهر (داكن / فاتح)"},{"az","TEMA (QARANLIQ / İŞIQLI)"}
            }},
            { "lang_hdr", new Dictionary<string, string> {
                {"tr","🌐 DİL / LANGUAGE"},{"en","🌐 LANGUAGE"},{"de","🌐 SPRACHE / LANGUAGE"},{"fr","🌐 LANGUE / LANGUAGE"},
                {"es","🌐 IDIOMA / LANGUAGE"},{"ru","🌐 ЯЗЫК / LANGUAGE"},{"pt","🌐 IDIOMA / LANGUAGE"},{"it","🌐 LINGUA / LANGUAGE"},
                {"pl","🌐 JĘZYK / LANGUAGE"},{"uk","🌐 МОВА / LANGUAGE"},{"nl","🌐 TAAL / LANGUAGE"},{"ja","🌐 言語 / LANGUAGE"},
                {"ko","🌐 언어 / LANGUAGE"},{"zh","🌐 语言 / LANGUAGE"},{"ar","🌐 اللغة / LANGUAGE"},{"az","🌐 DİL / LANGUAGE"}
            }},
            { "awake", new Dictionary<string, string> {
                {"tr","☕ Uyanık"},{"en","☕ Awake"},{"de","☕ Wach"},{"fr","☕ Éveillé"},
                {"es","☕ Activo"},{"ru","☕ Не спать"},{"pt","☕ Ativo"},{"it","☕ Sveglio"},
                {"pl","☕ Aktywny"},{"uk","☕ Не спати"},{"nl","☕ Wakker"},{"ja","☕ スリープ防止"},
                {"ko","☕ 절전 방지"},{"zh","☕ 防休眠"},{"ar","☕ إبقاء نشطاً"},{"az","☕ Oyaq"}
            }},
            { "lang_changed", new Dictionary<string, string> {
                {"tr","Dil değiştirildi: "},{"en","Language changed: "},{"de","Sprache geändert: "},{"fr","Langue modifiée : "},
                {"es","Idioma cambiado: "},{"ru","Язык изменён: "},{"pt","Idioma alterado: "},{"it","Lingua cambiata: "},
                {"pl","Zmieniono język: "},{"uk","Мову змінено: "},{"nl","Taal gewijzigd: "},{"ja","言語を変更しました: "},
                {"ko","언어가 변경되었습니다: "},{"zh","语言已切换: "},{"ar","تم تغيير اللغة: "},{"az","Dil dəyişdirildi: "}
            }}
        };

        public static string T(string key)
        {
            Dictionary<string, string> d;
            if (CoreLabels.TryGetValue(key, out d))
            {
                string val;
                if (d.TryGetValue(CurrentLang, out val)) return val;
                if (d.TryGetValue("en", out val)) return val;
            }
            return key;
        }

        // ==================== LIVE VISUAL-TREE PHRASE TRANSLATOR (NON-TR -> EN CLEAN FALLBACK) ====================
        private static readonly KeyValuePair<string, string>[] PhraseMapTrToEn = new KeyValuePair<string, string>[]
        {
            new KeyValuePair<string, string>("MASAÜSTÜ", "DESKTOP"),
            new KeyValuePair<string, string>("BAŞLATMAK İÇİN TIKLA", "CLICK TO START"),
            new KeyValuePair<string, string>("İŞLEMCİ (CPU)", "PROCESSOR (CPU)"),
            new KeyValuePair<string, string>("BELLEK (RAM)", "MEMORY (RAM)"),
            new KeyValuePair<string, string>("EKRAN KARTI (GPU)", "GRAPHICS (GPU)"),
            new KeyValuePair<string, string>("SİSTEM PUANI", "SYSTEM SCORE"),
            new KeyValuePair<string, string>("PERFORMANS TESTİ", "BENCHMARK"),
            new KeyValuePair<string, string>("LAG TEŞHİSİ", "LAG DIAGNOSTICS"),
            new KeyValuePair<string, string>("Analiz Et", "Analyze"),
            new KeyValuePair<string, string>("Ölç", "Test"),
            new KeyValuePair<string, string>("Test Et", "Run Test"),
            new KeyValuePair<string, string>("DENGELİ", "BALANCED"),
            new KeyValuePair<string, string>("YARIŞ", "RACE"),
            new KeyValuePair<string, string>("Otomatik Oyun Algılama & Profil Motoru (74+ Oyun)", "Auto Game Detection & Profile Engine (74+ Games)"),
            new KeyValuePair<string, string>("Otomatik Algılama AKTİF", "Auto Detection ACTIVE"),
            new KeyValuePair<string, string>("+ Özel Oyun Ekle", "+ Add Custom Game"),
            new KeyValuePair<string, string>("Derin Windows & Ekstrem RAM Optimizasyonu (Maksimum FPS + Minimum RAM)", "Deep Windows & Extreme RAM Optimization (Max FPS + Min RAM)"),
            new KeyValuePair<string, string>("FPS Göstergesi", "FPS Overlay"),
            new KeyValuePair<string, string>("RAM Temizleyici", "RAM Cleaner"),
            new KeyValuePair<string, string>("Uygulama Sınırla", "App Limiter"),
            new KeyValuePair<string, string>("Fan Kontrolü", "Fan Control"),
            new KeyValuePair<string, string>("Ekran Kaydı & SS", "Recorder & SS"),
            new KeyValuePair<string, string>("BIOS & Temizlik", "BIOS & Cleanup"),
            new KeyValuePair<string, string>("Tümü %100", "All 100%"),
            new KeyValuePair<string, string>("Tümü Oto", "All Auto"),
            new KeyValuePair<string, string>("Tümünü Uygula", "Apply All"),
            new KeyValuePair<string, string>("Geri Al", "Revert"),
            new KeyValuePair<string, string>("Varsayılana Dön", "Reset Default"),
            new KeyValuePair<string, string>("Kaydet", "Save"),
            new KeyValuePair<string, string>("Yenile", "Refresh"),
            new KeyValuePair<string, string>("Kapat", "Close"),
            new KeyValuePair<string, string>("Açık", "On"),
            new KeyValuePair<string, string>("Kapalı", "Off"),
            new KeyValuePair<string, string>("Ortak Senkron RGB (Tümü)", "Sync All RGB (Unified)"),
            new KeyValuePair<string, string>("Klavye RGB", "Keyboard RGB"),
            new KeyValuePair<string, string>("Mouse RGB", "Mouse RGB"),
            new KeyValuePair<string, string>("Kulaklık RGB", "Headset RGB"),
            new KeyValuePair<string, string>("16 Hazır Tema (12 Karanlık + 4 Aydınlık)", "16 Built-in Themes (12 Dark + 4 Light)"),
            new KeyValuePair<string, string>("Kendi Özel Temanı Oluştur (Tüm Renkleri Kendin Ayarla)", "Custom Theme Builder (Customize Every Color)"),
            new KeyValuePair<string, string>("Özel Temamı Uygula & Kaydet", "Apply & Save Custom Theme"),
            new KeyValuePair<string, string>("Hata / Öneri Gönder", "Send Bug Report / Feedback"),
            new KeyValuePair<string, string>("Yeni sürüm kontrol et ve tek tıkla güncelle", "Check for updates and update with 1 click"),
            new KeyValuePair<string, string>("Oyun içi FPS HUD'u aç/kapat", "Toggle in-game FPS HUD"),
            new KeyValuePair<string, string>("Tek tıkla RAM temizle", "1-click RAM clean")
        };

        private static string TranslateString(string orig)
        {
            if (string.IsNullOrEmpty(orig) || CurrentLang == "tr") return orig;
            string s = orig;
            for (int i = 0; i < PhraseMapTrToEn.Length; i++)
            {
                if (s.IndexOf(PhraseMapTrToEn[i].Key, StringComparison.Ordinal) >= 0)
                    s = s.Replace(PhraseMapTrToEn[i].Key, PhraseMapTrToEn[i].Value);
            }
            return s;
        }

        public static void ApplyToVisualTree(DependencyObject root)
        {
            if (root == null) return;
            try
            {
                if (root is TextBlock)
                {
                    TextBlock tb = (TextBlock)root;
                    if (!string.IsNullOrEmpty(tb.Text))
                    {
                        string orig;
                        if (!OriginalTextMap.TryGetValue(tb, out orig))
                        {
                            orig = tb.Text;
                            OriginalTextMap.Add(tb, orig);
                        }
                        string translated = TranslateString(orig);
                        if (tb.Text != translated) tb.Text = translated;
                    }
                }
                else if (root is ContentControl && !(root is Window) && !(root is ScrollViewer))
                {
                    ContentControl cc = (ContentControl)root;
                    string str = cc.Content as string;
                    if (!string.IsNullOrEmpty(str))
                    {
                        string orig;
                        if (!OriginalTextMap.TryGetValue(cc, out orig))
                        {
                            orig = str;
                            OriginalTextMap.Add(cc, orig);
                        }
                        string translated = TranslateString(orig);
                        if (str != translated) cc.Content = translated;
                    }
                }

                int count = VisualTreeHelper.GetChildrenCount(root);
                for (int i = 0; i < count; i++)
                {
                    ApplyToVisualTree(VisualTreeHelper.GetChild(root, i));
                }

                // Also walk logical children for non-visible tabs/panels!
                foreach (object child in LogicalTreeHelper.GetChildren(root))
                {
                    DependencyObject dep = child as DependencyObject;
                    if (dep != null) ApplyToVisualTree(dep);
                }
            }
            catch { }
        }
    }
}
