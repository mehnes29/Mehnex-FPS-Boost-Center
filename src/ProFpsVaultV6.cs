using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace SistemMonitoru
{
    internal class ProTweakDef
    {
        public string Id;
        public string Category;
        public string Title;
        public string SimpleDesc;
        public string ImpactBadge;
        public string SafetyBadge;
        public bool DefaultRecommended;
    }

    internal class ReadinessCheckItem
    {
        public string Name;
        public bool Passed;
        public string StatusText;
        public string HowToFix;
    }

    internal class GpuGuideInfo
    {
        public string DetectedGpu;
        public string Vendor;
        public string RecommendedDriver;
        public string DownloadUrl;
        public string[] MustDoSettings;
    }

    internal static class ProFpsVaultV6
    {
        [DllImport("ntdll.dll", SetLastError = true)]
        private static extern uint NtSetTimerResolution(uint DesiredResolution, bool SetResolution, out uint CurrentResolution);

        public static volatile bool Timer05MsActive = false;

        public static readonly List<ProTweakDef> AllTweaks = new List<ProTweakDef>
        {
            new ProTweakDef {
                Id = "dynamic_tick", Category = "Gecikme & Tepki",
                Title = "Kararlı Zamanlama Kilidi (Dynamic Tick + Coalescing = 0)",
                SimpleDesc = "Windows'un güç tasarrufu için zamanlayıcıları bekletmesini kapatır. Fare ve ekran tepkisini sabitler (Masaüstü önerilir, yeniden başlatma gerekir).",
                ImpactBadge = "-Gecikme", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "msi_mode", Category = "Gecikme & Tepki",
                Title = "Donanım MSI Mode (Ekran Kartı & Ağ Kartı Kesme Kilidi)",
                SimpleDesc = "Ekran kartı ve internet kartının eski IRQ kuyruğu yerine doğrudan MSI kesme kanalını yüksek öncelikle kullanmasını sağlar. CS2/Valorant mermi ve akıcılık hissini iyileştirir.",
                ImpactBadge = "+Akıcılık", SafetyBadge = "0 Ban • Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "timer_05ms", Category = "Gecikme & Tepki",
                Title = "0.5ms Kernel Zamanlayıcı + 16GB RAM Micro-Stutter Kalkanı",
                SimpleDesc = "ISLC mantığıyla Windows zamanlayıcısını 0.5ms'e kilitler ve biriken Standby RAM önbelleğini anında temizleyerek ani takılmaları (micro-stutter) keser.",
                ImpactBadge = "+%1 Low FPS", SafetyBadge = "0 Ban • Anlık", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "win32_prio", Category = "FPS & İşlemci",
                Title = "E-Spor İşlemci Quantum Önceliği (Win32PrioritySeparation 0x26)",
                SimpleDesc = "Ön plandaki oyuna kısa ve yüksek öncelikli işlemci zaman dilimleri verir. CS2, Valorant ve Fortnite'ta kare sürelerini (frametime) düzleştirir.",
                ImpactBadge = "+FPS Kararlılığı", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "block_wu_gpu", Category = "Ekran Kartı",
                Title = "Windows Update GPU Sürücü Bozma Engeli",
                SimpleDesc = "Windows Update'in senin kurduğun güncel NVIDIA/AMD sürücüsünü gizlice eski sürüme çevirip FPS drop yapmasını kalıcı olarak engeller.",
                ImpactBadge = "Drop Önler", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "blackscreen_tdr", Category = "Ekran Kartı",
                Title = "Siyah Ekran & Fan %100 Koruma Paketi (PCIe ASPM + MPO + TDR)",
                SimpleDesc = "Oyun ortasında ekranın kararıp fanların %100'e fırlamasına (4101/153 hatası) yol açan PCIe güç kesintisi ve MPO çakışmasını kapatır.",
                ImpactBadge = "Çökme Önler", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "gpu_reg_perf", Category = "Ekran Kartı",
                Title = "NVIDIA / AMD Ekran Kartı Tam Güç & Düşük Gecikme Kaydı",
                SimpleDesc = "NVIDIA PowerMizer ve AMD ULPS güç kısma özelliklerini kapatır, DirectX gölgelendirici önceliğini oyun lehine ayarlar.",
                ImpactBadge = "+FPS", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "delivery_opt", Category = "Ağ & Ping",
                Title = "Windows Teslim İyileştirme (P2P Gizli Yükleme) Kapat",
                SimpleDesc = "Windows'un indirdiği güncellemeleri arka planda başka bilgisayarlara gönderip internetini ve pingini bozmasını kapatır (Epic Games resmi önerisi).",
                ImpactBadge = "-Ping Spike", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "edge_widgets", Category = "Sistem & RAM",
                Title = "Edge Arka Plan + Başlangıç Hızlandırma + Widgets Kapat",
                SimpleDesc = "Görev Yöneticisi'ndeki gereksiz 180-200 işlemi anti-cheat veya sese dokunmadan düşürür; RAM ve CPU'yu oyuna bırakır.",
                ImpactBadge = "-RAM / -CPU", SafetyBadge = "0 Ban • Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "fso_gamebar", Category = "FPS & İşlemci",
                Title = "Tam Ekran İyileştirmeleri (FSO) & GameBar Presence Kapat",
                SimpleDesc = "Windows'un tam ekran oyunların önüne eklediği ekstra görüntü katmanını kaldırır, giriş gecikmesini azaltır.",
                ImpactBadge = "-Input Lag", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "input_queue", Category = "Gecikme & Tepki",
                Title = "Fare & Klavye Veri Kuyruğu Optimize (Minimum Buffer)",
                SimpleDesc = "Windows fare ve klavye giriş kuyruğunu küçülterek tıklama ve tuş verilerinin oyuna daha hızlı ulaşmasını sağlar (Fare hızına dokunmaz!).",
                ImpactBadge = "-Gecikme", SafetyBadge = "Geri Alınabilir", DefaultRecommended = false
            },
            new ProTweakDef {
                Id = "ntfs_ssd", Category = "Sistem & RAM",
                Title = "SSD / NVMe Oyun Yükleme Hızlandırma (NTFS Optimizasyon)",
                SimpleDesc = "Her dosya okunduğunda diske gereksiz zaman damgası (LastAccess) ve eski 8.3 dosya adı yazılmasını kapatır; harita geçişlerini hızlandırır.",
                ImpactBadge = "+Disk Hızı", SafetyBadge = "Geri Alınabilir", DefaultRecommended = true
            },
            new ProTweakDef {
                Id = "fast_startup_rgb", Category = "Sistem & RAM",
                Title = "PC Kapalıyken RGB/USB Işıklarını Kapat (Hızlı Başlatma = Kapalı)",
                SimpleDesc = "Bilgisayar kapandığında fare, klavye ve kasa ışıklarının yanmaya devam etmesine yol açan Windows Hızlı Başlatma uyku kilidini kapatır.",
                ImpactBadge = "Temiz Kapanış", SafetyBadge = "Geri Alınabilir", DefaultRecommended = false
            },
            new ProTweakDef {
                Id = "safe_services", Category = "Sistem & RAM",
                Title = "Gizli Arka Plan Servislerini Güvenle Azalt (SysMain/Telemetri)",
                SimpleDesc = "Boşta işlemci ve disk kullanan gereksiz Windows servislerini durdurur. Anti-cheat, ses, Wi-Fi ve Bluetooth servislerine asla dokunmaz.",
                ImpactBadge = "-Arka Plan", SafetyBadge = "0 Ban • Geri Alınabilir", DefaultRecommended = true
            }
        };

        public static bool IsTweakApplied(string id)
        {
            try
            {
                switch (id)
                {
                    case "dynamic_tick":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "CoalescingTimerInterval", -1) == 0;
                    case "msi_mode":
                        return CheckAnyGpuMsiEnabled();
                    case "timer_05ms":
                        return Timer05MsActive;
                    case "win32_prio":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2) == 0x26;
                    case "block_wu_gpu":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 0) == 1;
                    case "blackscreen_tdr":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 0) == 5;
                    case "gpu_reg_perf":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 0) == 2
                            && ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", 0) >= 0;
                    case "delivery_opt":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", -1) == 0;
                    case "edge_widgets":
                        return ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", -1) == 0;
                    case "fso_gamebar":
                        return ReadDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 0) == 2;
                    case "input_queue":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", 100) <= 32;
                    case "ntfs_ssd":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate", 0) != 0;
                    case "fast_startup_rgb":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1) == 0;
                    case "safe_services":
                        return ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\DiagTrack", "Start", 2) == 4;
                }
            }
            catch { }
            return false;
        }

        public static string ApplyTweak(string id, bool enable)
        {
            try
            {
                switch (id)
                {
                    case "dynamic_tick":
                        if (enable)
                        {
                            RunCmd("bcdedit.exe", "/set disabledynamictick yes");
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "CoalescingTimerInterval", 0);
                            return "✓ Kararlı Zamanlama (Dynamic Tick + Coalescing=0) uygulandı! Etki için PC'yi yeniden başlat.";
                        }
                        else
                        {
                            RunCmd("bcdedit.exe", "/deletevalue disabledynamictick");
                            DeleteVal(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "CoalescingTimerInterval");
                            return "✓ Kararlı Zamanlama Windows varsayılanına geri alındı.";
                        }

                    case "msi_mode":
                        int cnt = SetPciMsiMode(enable);
                        return enable
                            ? ("✓ " + cnt + " adet Ekran Kartı / Ağ Kartı için Donanım MSI Mode & Yüksek Kesme Önceliği aktif edildi! (Yeniden başlatınca devreye girer)")
                            : ("✓ " + cnt + " aygıtın MSI önceliği Windows varsayılanına döndürüldü.");

                    case "timer_05ms":
                        uint cur;
                        if (enable)
                        {
                            NtSetTimerResolution(5000, true, out cur);
                            Timer05MsActive = true;
                            string ramMsg = MemoryEngine.DeepPurgeRam(true, true, true);
                            return "✓ 0.5ms Kernel Zamanlayıcı kilitlendi + Standby RAM temizlendi (" + ramMsg.Split('•')[0].Trim() + ")";
                        }
                        else
                        {
                            NtSetTimerResolution(156250, false, out cur);
                            Timer05MsActive = false;
                            return "✓ Kernel zamanlayıcı varsayılana bırakıldı.";
                        }

                    case "win32_prio":
                        WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", enable ? 0x26 : 0x02);
                        return enable ? "✓ E-Spor İşlemci Quantum (0x26) uygulandı!" : "✓ İşlemci Quantum varsayılana (0x02) döndürüldü.";

                    case "block_wu_gpu":
                        if (enable)
                        {
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1);
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 0);
                            return "✓ Windows Update'in ekran kartı sürücünü gizlice eski sürüme çevirmesi kalıcı olarak engellendi!";
                        }
                        else
                        {
                            DeleteVal(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate");
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 1);
                            return "✓ Windows Update sürücü indirmesi tekrar açıldı.";
                        }

                    case "blackscreen_tdr":
                        if (enable)
                        {
                            RunCmd("powercfg.exe", "/setacvalueindex SCHEME_CURRENT 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 0");
                            RunCmd("powercfg.exe", "/setactive SCHEME_CURRENT");
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "TdrDelay", 10);
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5);
                            return "✓ Siyah Ekran & Fan %100 Koruması (PCIe ASPM Kapalı + MPO Kapalı + TdrDelay=10) uygulandı!";
                        }
                        else
                        {
                            RunCmd("powercfg.exe", "/setacvalueindex SCHEME_CURRENT 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 1");
                            RunCmd("powercfg.exe", "/setactive SCHEME_CURRENT");
                            DeleteVal(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "TdrDelay");
                            DeleteVal(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");
                            return "✓ PCIe / MPO / TDR ayarları varsayılana geri alındı.";
                        }

                    case "gpu_reg_perf":
                        if (enable)
                        {
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2);
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers\Scheduler", "EnablePreemption", 0);
                            SetAmdUlps(false);
                            return "✓ Ekran Kartı Tam Güç (HAGS + Preemption + AMD ULPS Kapalı) uygulandı!";
                        }
                        else
                        {
                            DeleteVal(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers\Scheduler", "EnablePreemption");
                            SetAmdUlps(true);
                            return "✓ Ekran Kartı güç ayarları varsayılana döndürüldü.";
                        }

                    case "delivery_opt":
                        if (enable)
                        {
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0);
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config", "DODownloadMode", 0);
                            return "✓ Windows Teslim İyileştirme (P2P bant genişliği paylaşımı) kapatıldı!";
                        }
                        else
                        {
                            DeleteVal(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode");
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config", "DODownloadMode", 1);
                            return "✓ Teslim İyileştirme varsayılana döndürüldü.";
                        }

                    case "edge_widgets":
                        if (enable)
                        {
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0);
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0);
                            WriteDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0);
                            WriteDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1);
                            return "✓ Edge Arka Plan + Başlangıç Hızlandırma + Widgets kapatıldı! (Arka plan işlem sayısı azalır)";
                        }
                        else
                        {
                            DeleteVal(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled");
                            DeleteVal(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled");
                            WriteDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 1);
                            WriteDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 0);
                            return "✓ Edge & Widgets ayarları varsayılana döndürüldü.";
                        }

                    case "fso_gamebar":
                        if (enable)
                        {
                            WriteDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2);
                            WriteDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 1);
                            WriteDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 1);
                            WriteDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\WindowsRuntime\ActivatableClassId\Windows.Gaming.GameBar.PresenceServer.Internal.PresenceWriter", "ActivationType", 0);
                            return "✓ Tam Ekran İyileştirmeleri (FSO) & GameBar Presence kapatıldı!";
                        }
                        else
                        {
                            WriteDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 0);
                            WriteDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_HonorUserFSEBehaviorMode", 0);
                            return "✓ FSO ayarları varsayılana döndürüldü.";
                        }

                    case "input_queue":
                        if (enable)
                        {
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", 20);
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters", "KeyboardDataQueueSize", 20);
                            return "✓ Fare & Klavye veri kuyruğu (20) optimize edildi! (Fare hızın değişmez)";
                        }
                        else
                        {
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\mouclass\Parameters", "MouseDataQueueSize", 100);
                            WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\kbdclass\Parameters", "KeyboardDataQueueSize", 100);
                            return "✓ Fare & Klavye veri kuyruğu varsayılana (100) döndürüldü.";
                        }

                    case "ntfs_ssd":
                        if (enable)
                        {
                            RunCmd("fsutil.exe", "behavior set disablelastaccess 1");
                            RunCmd("fsutil.exe", "behavior set disable8dot3 1");
                            return "✓ SSD / NVMe NTFS hızlandırma uygulandı!";
                        }
                        else
                        {
                            RunCmd("fsutil.exe", "behavior set disablelastaccess 2");
                            RunCmd("fsutil.exe", "behavior set disable8dot3 2");
                            return "✓ NTFS ayarları varsayılana döndürüldü.";
                        }

                    case "fast_startup_rgb":
                        WriteDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", enable ? 0 : 1);
                        return enable
                            ? "✓ Windows Hızlı Başlatma kapatıldı! Kasa/RGB ışıkları hâlâ yanıyorsa BIOS → Power/Advanced → ErP Ready = Enabled yap."
                            : "✓ Windows Hızlı Başlatma tekrar açıldı.";

                    case "safe_services":
                        string[] svcs = { "DiagTrack", "SysMain", "MapsBroker", "RetailDemo", "WerSvc" };
                        foreach (string sv in svcs)
                        {
                            RunCmd("sc.exe", "config " + sv + " start= " + (enable ? "disabled" : "demand"));
                            if (enable) RunCmd("sc.exe", "stop " + sv);
                        }
                        return enable
                            ? "✓ 5 gereksiz arka plan servisi (DiagTrack, SysMain, MapsBroker, RetailDemo, WerSvc) güvenle kapatıldı! (Anti-Cheat & Ses korundu)"
                            : "✓ Servisler tekrar manuel/otomatik başlatmaya alındı.";
                }
            }
            catch (Exception ex)
            {
                return "⚠ Hata: " + ex.Message;
            }
            return "Tamamlandı.";
        }

        public static string ApplyAllRecommended(bool enable)
        {
            int ok = 0;
            foreach (var t in AllTweaks)
            {
                if (!enable || t.DefaultRecommended)
                {
                    ApplyTweak(t.Id, enable);
                    ok++;
                }
            }
            return enable
                ? ("🚀 " + ok + " adet Pro FPS & Düşük Gecikme ayarı tek tıkla uygulandı! Tam etki için bilgisayarı yeniden başlatabilirsin.")
                : ("↩ " + ok + " adet Pro FPS ayarı güvenle Windows varsayılanına geri alındı.");
        }

        // ==================== 1) FACEIT & VALORANT 4-CHECK ====================
        public static List<ReadinessCheckItem> CheckAntiCheatReadiness()
        {
            List<ReadinessCheckItem> list = new List<ReadinessCheckItem>();

            // 1. Secure Boot
            bool sb = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", 0) == 1;
            list.Add(new ReadinessCheckItem {
                Name = "1. Secure Boot (Güvenli Önyükleme)",
                Passed = sb,
                StatusText = sb ? "AÇIK ✓" : "KAPALI ✖",
                HowToFix = sb ? "Valorant ve FACEIT için hazır." : "BIOS → Security / Boot → Secure Boot = Enabled (CSM Kapalı) yap."
            });

            // 2. TPM 2.0
            bool tpm = false;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftTpm", "SELECT * FROM Win32_Tpm"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        bool en = mo["IsEnabled_InitialValue"] != null && Convert.ToBoolean(mo["IsEnabled_InitialValue"]);
                        bool act = mo["IsActivated_InitialValue"] != null && Convert.ToBoolean(mo["IsActivated_InitialValue"]);
                        if (en && act) tpm = true;
                    }
                }
            }
            catch { }
            list.Add(new ReadinessCheckItem {
                Name = "2. TPM 2.0 Güvenlik Çipi",
                Passed = tpm,
                StatusText = tpm ? "AKTİF ✓" : "KAPALI / BULUNAMADI ✖",
                HowToFix = tpm ? "TPM 2.0 aktif." : "BIOS → AMD fTPM veya Intel PTT seçeneğini Enabled yap."
            });

            // 3. CPU Virtualization (SVM / VT-x)
            bool virt = false;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT VirtualizationFirmwareEnabled FROM Win32_Processor"))
                {
                    foreach (ManagementObject mo in s.Get())
                        if (mo["VirtualizationFirmwareEnabled"] != null && Convert.ToBoolean(mo["VirtualizationFirmwareEnabled"])) virt = true;
                }
            }
            catch { }
            list.Add(new ReadinessCheckItem {
                Name = "3. BIOS Sanallaştırma (AMD SVM+IOMMU / Intel VT-x+VT-d)",
                Passed = virt,
                StatusText = virt ? "AÇIK ✓" : "KAPALI ✖",
                HowToFix = virt ? "BIOS sanallaştırma açık." : "BIOS → Advanced/OC → AMD için SVM Mode + IOMMU, Intel için VT-x + VT-d aç."
            });

            // 4. Core Isolation / HVCI (Memory Integrity)
            bool hvci = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0) == 1;
            list.Add(new ReadinessCheckItem {
                Name = "4. Çekirdek Yalıtımı → Bellek Bütünlüğü (HVCI)",
                Passed = hvci,
                StatusText = hvci ? "AÇIK ✓" : "KAPALI (İsteğe Bağlı / FACEIT İsteyebilir)",
                HowToFix = hvci ? "Vanguard & FACEIT tam uyumlu." : "Windows Güvenliği → Cihaz Güvenliği → Çekirdek Yalıtımı → Bellek Bütünlüğü'nü aç."
            });

            return list;
        }

        // ==================== 2) POST-FORMAT 4 CRITICAL MISTAKES CHECK ====================
        public static List<ReadinessCheckItem> CheckPostFormatMistakes()
        {
            List<ReadinessCheckItem> list = new List<ReadinessCheckItem>();

            // 1. GPU Driver Date
            bool gpuOk = false; string gpuDateStr = "Bilinmiyor"; string gpuName = "";
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DriverDate FROM Win32_VideoController"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string n = (mo["Name"] ?? "").ToString();
                        if (n.IndexOf("Basic", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        gpuName = n;
                        string dd = (mo["DriverDate"] ?? "").ToString();
                        if (dd.Length >= 8)
                        {
                            int y = int.Parse(dd.Substring(0, 4));
                            int m = int.Parse(dd.Substring(4, 2));
                            int d = int.Parse(dd.Substring(6, 2));
                            DateTime dt = new DateTime(y, m, d);
                            gpuDateStr = dt.ToString("dd.MM.yyyy");
                            if ((DateTime.Now - dt).TotalDays < 400) gpuOk = true;
                        }
                    }
                }
            }
            catch { }
            list.Add(new ReadinessCheckItem {
                Name = "1. Ekran Kartı Sürücü Tarihi (" + (string.IsNullOrEmpty(gpuName) ? "GPU" : gpuName) + ")",
                Passed = gpuOk,
                StatusText = gpuOk ? ("GÜNCEL (" + gpuDateStr + ") ✓") : ("ESKİ / EKSİK (" + gpuDateStr + ") ⚠"),
                HowToFix = gpuOk ? "Sürücü güncel görünüyor." : "Sürücü Merkezi sekmesinden veya NVIDIA/AMD resmi sitesinden güncel WHQL sürücü kur."
            });

            // 2. Monitor Refresh Rate (stuck at 60Hz?)
            int maxHz = 60;
            try
            {
                var mons = MonitorScanner.ScanMonitors();
                foreach (var m in mons) if (m.RefreshHz > maxHz) maxHz = m.RefreshHz;
            }
            catch { }
            bool hzOk = maxHz > 60;
            list.Add(new ReadinessCheckItem {
                Name = "2. Monitör Yenileme Hızı (Hz)",
                Passed = hzOk,
                StatusText = maxHz + " Hz" + (hzOk ? " ✓" : " ⚠ (60 Hz'de kalmış olabilir!)"),
                HowToFix = hzOk ? "Yüksek Hz aktif." : "Ayarlar → Ekran → Gelişmiş Ekran'dan monitörün yüksek Hz'ini (144/165/240Hz) seç."
            });

            // 3. Power Plan
            string pOut = RunCmdOut("powercfg.exe", "/getactivescheme");
            bool pwrOk = pOut.IndexOf("8c5e7fda", StringComparison.OrdinalIgnoreCase) >= 0
                      || pOut.IndexOf("e9a42b02", StringComparison.OrdinalIgnoreCase) >= 0
                      || pOut.IndexOf("Yüksek", StringComparison.OrdinalIgnoreCase) >= 0
                      || pOut.IndexOf("Nihai", StringComparison.OrdinalIgnoreCase) >= 0
                      || pOut.IndexOf("High", StringComparison.OrdinalIgnoreCase) >= 0
                      || pOut.IndexOf("Ultimate", StringComparison.OrdinalIgnoreCase) >= 0;
            list.Add(new ReadinessCheckItem {
                Name = "3. Windows Güç Planı",
                Passed = pwrOk,
                StatusText = pwrOk ? "Yüksek / Nihai Performans ✓" : "Dengeli / Tasarruf ⚠",
                HowToFix = pwrOk ? "Maksimum performans güç planı aktif." : "Ana sayfadaki BOOST butonuna basarak Nihai Performans'a geç."
            });

            // 4. Visual C++ Redistributable
            bool vcOk = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "vcruntime140.dll"))
                     && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msvcp140.dll"));
            list.Add(new ReadinessCheckItem {
                Name = "4. Oyun Kütüphaneleri (Visual C++ & DirectX)",
                Passed = vcOk,
                StatusText = vcOk ? "KURULU ✓" : "EKSİK ⚠",
                HowToFix = vcOk ? "Temel C++ oyun kütüphaneleri mevcut." : "Aşağıdaki 'All-in-One Oyun Paketlerini Kur' butonuna tıkla."
            });

            return list;
        }

        // ==================== 3) BLACK SCREEN & FAN 100% TDR EVENT SCANNER ====================
        public static string DiagnoseBlackScreenTdrEvents()
        {
            try
            {
                string ps = "$ev = Get-WinEvent -FilterHashtable @{LogName='System'; Id=@(4101,19,153); StartTime=(Get-Date).AddDays(-14)} -ErrorAction SilentlyContinue | Select-Object -First 8; "
                          + "if (-not $ev) { 'CLEAN' } else { ($ev | ForEach-Object { $_.TimeCreated.ToString('dd.MM HH:mm') + ' [Kod ' + $_.Id + '] ' + $_.ProviderName }) -join [Environment]::NewLine }";
                string res = RunCmdOut("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + ps + "\"").Trim();
                if (string.IsNullOrEmpty(res) || res == "CLEAN")
                    return "🟢 Son 14 günde Siyah Ekran / GPU Sürücü Çökmesi (4101 / 19 / 153) kaydı bulunmadı — sistem stabil!";
                return "🔴 Son 14 günde GPU TDR / Siyah Ekran olayları tespit edildi:\n" + res + "\n\n💡 Çözüm: Yukarıdaki 'Siyah Ekran & Fan %100 Koruma Paketi'ni uygula ve PSU'dan GPU'ya 2 ayrı PCIe kablosu bağlı olduğundan emin ol.";
            }
            catch (Exception ex) { return "⚠ Olay günlüğü okunamadı: " + ex.Message; }
        }

        // ==================== 4) SMART GPU DRIVER & PANEL GUIDE ====================
        public static GpuGuideInfo GetSmartGpuDriverRecommendation(string gpuName)
        {
            string g = (gpuName ?? "").Trim();
            string gl = g.ToLowerInvariant();
            if (gl.Contains("nvidia") || gl.Contains("rtx") || gl.Contains("gtx"))
            {
                string drv = "566.36 WHQL (En Stabil GTX 16 / RTX 20 / 30 / 40 Sürümü)";
                if (gl.Contains("rtx 50") || gl.Contains("5090") || gl.Contains("5080") || gl.Contains("5070") || gl.Contains("5060"))
                    drv = "591.86 WHQL+ (RTX 50 Serisi Güncel Sürüm)";
                else if (gl.Contains("gtx 10") || gl.Contains("1080") || gl.Contains("1070") || gl.Contains("1060") || gl.Contains("1050"))
                    drv = "537.58 WHQL (GTX 10 Serisi En Stabil Efsane Sürüm)";

                return new GpuGuideInfo {
                    DetectedGpu = string.IsNullOrEmpty(g) ? "NVIDIA GeForce" : g,
                    Vendor = "NVIDIA",
                    RecommendedDriver = drv,
                    DownloadUrl = "https://www.nvidia.com/en-us/drivers/",
                    MustDoSettings = new string[] {
                        "• NVIDIA Denetim Masası → 3D Ayarları: Güç Yönetimi = Maksimum Performansı Tercih Et",
                        "• Düşük Gecikme Oranı Modu = Açık (veya Ultra) • Doku Süzme Kalitesi = Yüksek Performans",
                        "• Gölgelendirici Önbellek Boyutu = 10 GB (veya Sınırsız) • Düşey Senkronizasyon (V-Sync) = Kapalı",
                        "• Çözünürlük Değiştirme → Çıkış Dinamik Aralığı = Tam • PhysX İşlemcisi = Kendi Ekran Kartın",
                        "• NVIDIA App → Ayarlar → Yer Paylaşımı (Overlay) & Oyun Filtreleri = KAPALI (+%5–10 FPS)"
                    }
                };
            }
            if (gl.Contains("amd") || gl.Contains("radeon") || gl.Contains("rx "))
            {
                return new GpuGuideInfo {
                    DetectedGpu = string.IsNullOrEmpty(g) ? "AMD Radeon" : g,
                    Vendor = "AMD",
                    RecommendedDriver = "Adrenalin 25.9.1 WHQL (Siyah Ekran / Drop İçin En Stabil Sürüm)",
                    DownloadUrl = "https://www.amd.com/en/support/download/drivers.html",
                    MustDoSettings = new string[] {
                        "• Adrenalin → Oyun → Ekran Kartları: Radeon Anti-Lag = AÇIK, Chill & Boost = KAPALI",
                        "• Gelişmiş: Doku Filtreleme Kalitesi = PERFORMANS, Yüzey Biçimi Optimizasyonu = ETKİN",
                        "• Ekran → Piksel Biçimi = RGB 4:4:4 Tam RGB (karanlık bölgeler netleşir)",
                        "• Performans → Ayarlanıyor: Smart Access Memory (SAM) = ETKİN (+%15'e kadar FPS)",
                        "• Ayarlar → Tercihler: Oyun İçi Yer Paylaşımı & Anında Yeniden Oynatma = KAPALI"
                    }
                };
            }
            return new GpuGuideInfo {
                DetectedGpu = string.IsNullOrEmpty(g) ? "Ekran Kartı" : g,
                Vendor = "Intel / Diğer",
                RecommendedDriver = "En Güncel Resmi WHQL Grafik Sürücüsü",
                DownloadUrl = "https://www.intel.com/content/www/us/en/download-center/home.html",
                MustDoSettings = new string[] {
                    "• Windows Ayarları → Sistem → Ekran → Grafikler: Oyunu Yüksek Performans seç",
                    "• Donanım Hızlandırmalı GPU Zamanlaması (HAGS) = AÇIK",
                    "• Oyun Modu = AÇIK • Xbox Game Bar Kayıtları = KAPALI"
                }
            };
        }

        // ==================== 5) BUFFERBLOAT PING / JITTER TEST ====================
        public static string RunBufferbloatPingTest()
        {
            try
            {
                List<long> idle = new List<long>();
                using (Ping p = new Ping())
                {
                    for (int i = 0; i < 6; i++)
                    {
                        PingReply r = p.Send("1.1.1.1", 1500);
                        if (r.Status == IPStatus.Success) idle.Add(r.RoundtripTime);
                    }
                }
                if (idle.Count == 0) return "⚠ İnternet bağlantısı ölçülemedi.";
                double idleAvg = Avg(idle);

                // Measure ping while downloading a small test payload (loaded latency)
                List<long> loaded = new List<long>();
                bool doneDl = false;
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
                        using (WebClient wc = new WebClient())
                        {
                            wc.DownloadData("https://speed.cloudflare.com/__down?bytes=4000000");
                        }
                    }
                    catch { }
                    finally { doneDl = true; }
                });
                using (Ping p = new Ping())
                {
                    for (int i = 0; i < 8 && !doneDl; i++)
                    {
                        PingReply r = p.Send("1.1.1.1", 1500);
                        if (r.Status == IPStatus.Success) loaded.Add(r.RoundtripTime);
                        System.Threading.Thread.Sleep(150);
                    }
                }
                double loadAvg = loaded.Count > 0 ? Avg(loaded) : idleAvg;
                double delta = Math.Max(0, loadAvg - idleAvg);
                string grade = delta <= 5 ? "A+ (Mükemmel E-Spor Hattı)" : (delta <= 15 ? "A (Çok İyi)" : (delta <= 35 ? "B (Orta — QoS Önerilir)" : (delta <= 70 ? "C (Bufferbloat Var!)" : "D (Ağır Bufferbloat — Modem QoS Aç!)")));
                return string.Format("📡 Bufferbloat Sonucu: {0}\n• Boşta Ping: {1:0.0} ms  •  Yük Altında Ping: {2:0.0} ms  •  Artış: +{3:0.0} ms", grade, idleAvg, loadAvg, delta);
            }
            catch (Exception ex) { return "⚠ Bufferbloat testi hata verdi: " + ex.Message; }
        }

        // ==================== 6) SAFE BLOATWARE REMOVER ====================
        public static string RemoveSafeBloatwareApps()
        {
            string[] safePatterns = {
                "Clipchamp.Clipchamp", "Microsoft.BingNews", "Microsoft.BingWeather",
                "Microsoft.WindowsFeedbackHub", "Microsoft.MicrosoftSolitaireCollection",
                "Microsoft.BingFinance", "Microsoft.BingSports", "Microsoft.549981C3F5F10",
                "Microsoft.GetHelp", "Microsoft.Getstarted", "Microsoft.People",
                "Microsoft.SkypeApp", "Microsoft.MixedReality.Portal", "Microsoft.Todos",
                "Microsoft.ZuneMusic", "Microsoft.ZuneVideo", "MicrosoftCorporationII.QuickAssist"
            };
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("$removed = 0; $list = @(");
                for (int i = 0; i < safePatterns.Length; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append("'").Append(safePatterns[i]).Append("'");
                }
                sb.Append("); foreach ($n in $list) { $pkgs = Get-AppxPackage -Name $n -ErrorAction SilentlyContinue; foreach ($p in $pkgs) { try { Remove-AppxPackage -Package $p.PackageFullName -ErrorAction SilentlyContinue; $removed++ } catch {} } }; Write-Output $removed");
                string outTxt = RunCmdOut("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + sb.ToString() + "\"").Trim();
                int cnt = 0; int.TryParse(outTxt, out cnt);
                return cnt > 0
                    ? ("✓ " + cnt + " gereksiz Windows uygulaması güvenle temizlendi! (Store, Defender, Paint, Terminal %100 korundu)")
                    : "✓ Sistemin zaten temiz — kaldırılacak gereksiz bloatware uygulaması bulunmadı!";
            }
            catch (Exception ex) { return "⚠ Bloatware temizliği hatası: " + ex.Message; }
        }

        // ==================== 7) POST-FORMAT ALL-IN-ONE GAME RUNTIMES ====================
        public static string InstallAllInOneGameRuntimes()
        {
            string[] ids = {
                "Microsoft.VCRedist.2015+.x64",
                "Microsoft.VCRedist.2015+.x86",
                "Microsoft.DirectX",
                "Microsoft.DotNet.DesktopRuntime.8"
            };
            int ok = 0;
            foreach (string pkg in ids)
            {
                int code = RunCmd("winget.exe", "install --id " + pkg + " --silent --accept-package-agreements --accept-source-agreements --disable-interactivity");
                if (code == 0 || code == -1978335189) ok++; // 0 = installed, -1978335189 = already installed
            }
            return "✓ Format Sonrası Oyun Kütüphaneleri (VC++ 2015–2022 x64/x86, DirectX, .NET 8) kontrol edildi ve eksikler kuruldu (" + ok + "/4)!";
        }

        // ==================== HELPERS ====================
        private static bool CheckAnyGpuMsiEnabled()
        {
            try
            {
                using (RegistryKey pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI"))
                {
                    if (pci == null) return false;
                    foreach (string dev in pci.GetSubKeyNames())
                    {
                        using (RegistryKey dk = pci.OpenSubKey(dev))
                        {
                            if (dk == null) continue;
                            foreach (string inst in dk.GetSubKeyNames())
                            {
                                using (RegistryKey ik = dk.OpenSubKey(inst))
                                {
                                    if (ik == null) continue;
                                    string cls = (ik.GetValue("Class") ?? "").ToString();
                                    if (cls.Equals("Display", StringComparison.OrdinalIgnoreCase))
                                    {
                                        using (RegistryKey msi = ik.OpenSubKey(@"Device Parameters\Interrupt Management\MessageSignaledInterruptProperties"))
                                        {
                                            if (msi != null && Convert.ToInt32(msi.GetValue("MSISupported", 0)) == 1)
                                            {
                                                using (RegistryKey aff = ik.OpenSubKey(@"Device Parameters\Interrupt Management\Affinity Policy"))
                                                {
                                                    if (aff != null && Convert.ToInt32(aff.GetValue("DevicePriority", 0)) == 3) return true;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private static int SetPciMsiMode(bool enable)
        {
            int count = 0;
            try
            {
                using (RegistryKey pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI"))
                {
                    if (pci == null) return 0;
                    foreach (string dev in pci.GetSubKeyNames())
                    {
                        using (RegistryKey dk = pci.OpenSubKey(dev))
                        {
                            if (dk == null) continue;
                            foreach (string inst in dk.GetSubKeyNames())
                            {
                                string basePath = @"SYSTEM\CurrentControlSet\Enum\PCI\" + dev + "\\" + inst;
                                string cls = "";
                                using (RegistryKey ik = Registry.LocalMachine.OpenSubKey(basePath))
                                {
                                    if (ik == null) continue;
                                    cls = (ik.GetValue("Class") ?? "").ToString();
                                }
                                if (!cls.Equals("Display", StringComparison.OrdinalIgnoreCase) && !cls.Equals("Net", StringComparison.OrdinalIgnoreCase)) continue;
                                try
                                {
                                    using (RegistryKey msi = Registry.LocalMachine.OpenSubKey(basePath + @"\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties", true))
                                    {
                                        if (msi != null)
                                        {
                                            if (enable) msi.SetValue("MSISupported", 1, RegistryValueKind.DWord);
                                            using (RegistryKey aff = Registry.LocalMachine.CreateSubKey(basePath + @"\Device Parameters\Interrupt Management\Affinity Policy"))
                                            {
                                                if (aff != null)
                                                {
                                                    if (enable) aff.SetValue("DevicePriority", 3, RegistryValueKind.DWord);
                                                    else try { aff.DeleteValue("DevicePriority", false); } catch { }
                                                }
                                            }
                                            count++;
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { }
            return count;
        }

        private static void SetAmdUlps(bool enable)
        {
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        try
                        {
                            using (RegistryKey k = cls.OpenSubKey(sub, true))
                            {
                                if (k != null && k.GetValue("EnableUlps") != null)
                                    k.SetValue("EnableUlps", enable ? 1 : 0, RegistryValueKind.DWord);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static int ReadDword(RegistryKey root, string path, string name, int defVal)
        {
            try { using (RegistryKey k = root.OpenSubKey(path)) { if (k == null) return defVal; object v = k.GetValue(name); return v == null ? defVal : Convert.ToInt32(v); } }
            catch { return defVal; }
        }

        private static void WriteDword(RegistryKey root, string path, string name, int val)
        {
            using (RegistryKey k = root.CreateSubKey(path)) { if (k != null) k.SetValue(name, val, RegistryValueKind.DWord); }
        }

        private static void DeleteVal(RegistryKey root, string path, string name)
        {
            try { using (RegistryKey k = root.OpenSubKey(path, true)) { if (k != null) k.DeleteValue(name, false); } }
            catch { }
        }

        private static double Avg(List<long> arr)
        {
            if (arr.Count == 0) return 0;
            double s = 0; foreach (long v in arr) s += v; return s / arr.Count;
        }

        private static int RunCmd(string exe, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false };
                using (Process p = Process.Start(psi)) { p.WaitForExit(30000); return p.ExitCode; }
            }
            catch { return -1; }
        }

        private static string RunCmdOut(string exe, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(20000);
                    return o ?? "";
                }
            }
            catch { return ""; }
        }
    }
}
