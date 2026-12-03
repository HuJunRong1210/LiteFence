using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Forms;

namespace LiteFence
{
    public static class LayoutModeNames
    {
        public const string Grid = "Grid";
        public const string Free = "Free";
    }

    public static class ThemeModeNames
    {
        public const string System = "System";
        public const string Dark = "Dark";
        public const string Light = "Light";
    }

    [DataContract]
    public class FenceItemConfig
    {
        [DataMember(Order = 0)]
        public string Path { get; set; }

        [DataMember(Order = 1, EmitDefaultValue = false)]
        public string CustomName { get; set; }

        [DataMember(Order = 2)]
        public int X { get; set; }

        [DataMember(Order = 3)]
        public int Y { get; set; }

        public string GetDisplayName()
        {
            if (!string.IsNullOrEmpty(CustomName))
            {
                return CustomName;
            }
            if (string.IsNullOrEmpty(Path))
            {
                return string.Empty;
            }
            string trimmed = Path.TrimEnd('\\');
            if (trimmed.Length == 2 && trimmed[1] == ':')
            {
                return trimmed;
            }
            string ext = System.IO.Path.GetExtension(trimmed);
            if (!string.IsNullOrEmpty(ext))
            {
                string lower = ext.ToLowerInvariant();
                if (lower == ".lnk" || lower == ".url")
                {
                    return System.IO.Path.GetFileNameWithoutExtension(trimmed);
                }
            }
            string name = System.IO.Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? trimmed : name;
        }
    }

    [DataContract]
    public class FenceBoxConfig
    {
        [DataMember(Order = 0)]
        public string Id { get; set; }

        [DataMember(Order = 1)]
        public string Title { get; set; }

        [DataMember(Order = 2)]
        public int X { get; set; }

        [DataMember(Order = 3)]
        public int Y { get; set; }

        [DataMember(Order = 4)]
        public int Width { get; set; }

        [DataMember(Order = 5)]
        public int Height { get; set; }

        [DataMember(Order = 6)]
        public bool Collapsed { get; set; }

        [DataMember(Order = 7)]
        public bool Locked { get; set; }

        [DataMember(Order = 8)]
        public string LayoutMode { get; set; }

        [DataMember(Order = 9)]
        public List<FenceItemConfig> Items { get; set; }

        public FenceBoxConfig()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = "新收纳框";
            LayoutMode = LayoutModeNames.Grid;
            Items = new List<FenceItemConfig>();
        }
    }

    [DataContract]
    public class AppConfig
    {
        [DataMember(Order = 0)]
        public string ThemeMode { get; set; }

        [DataMember(Order = 1)]
        public int OpacityPercent { get; set; }

        [DataMember(Order = 2)]
        public bool BoxesVisible { get; set; }

        [DataMember(Order = 3)]
        public bool HideDesktopIconsOnStart { get; set; }

        [DataMember(Order = 4)]
        public bool HideTrayIcon { get; set; }

        [DataMember(Order = 5)]
        public bool HideTrayIconTipShown { get; set; }

        [DataMember(Order = 6)]
        public bool AutoHideHeader { get; set; }

        [DataMember(Order = 7)]
        public bool SnapEdges { get; set; }

        [DataMember(Order = 8)]
        public bool AllowBoxOverlap { get; set; }

        [DataMember(Order = 9)]
        public List<FenceBoxConfig> Boxes { get; set; }

        public AppConfig()
        {
            ApplyDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ApplyDefaults();
        }

        private void ApplyDefaults()
        {
            ThemeMode = ThemeModeNames.System;
            OpacityPercent = 90;
            BoxesVisible = true;
            HideDesktopIconsOnStart = false;
            HideTrayIcon = false;
            HideTrayIconTipShown = false;
            AutoHideHeader = true;
            SnapEdges = true;
            AllowBoxOverlap = false;
            Boxes = new List<FenceBoxConfig>();
        }
    }

    public static class ConfigStore
    {
        public static string ConfigFilePath
        {
            get
            {
                return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            }
        }

        public static AppConfig LoadOrCreate()
        {
            string path = ConfigFilePath;
            if (File.Exists(path))
            {
                try
                {
                    byte[] raw = File.ReadAllBytes(path);
                    int offset = 0;
                    if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
                    {
                        offset = 3;
                    }
                    using (MemoryStream ms = new MemoryStream(raw, offset, raw.Length - offset))
                    {
                        DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
                        AppConfig cfg = serializer.ReadObject(ms) as AppConfig;
                        if (cfg != null)
                        {
                            Normalize(cfg);
                            return cfg;
                        }
                    }
                }
                catch
                {
                    // Fall back to defaults if config is corrupted
                }
            }

            AppConfig created = CreateDefault();
            Save(created);
            return created;
        }

        public static void Save(AppConfig config)
        {
            if (config == null)
            {
                return;
            }
            Normalize(config);
            string path = ConfigFilePath;
            string tmpPath = path + ".tmp";
            using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, true, true, "  "))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
                serializer.WriteObject(writer, config);
                writer.Flush();
            }
            if (File.Exists(path))
            {
                File.Replace(tmpPath, path, null);
            }
            else
            {
                File.Move(tmpPath, path);
            }
        }

        private static void Normalize(AppConfig cfg)
        {
            if (string.IsNullOrEmpty(cfg.ThemeMode))
            {
                cfg.ThemeMode = ThemeModeNames.System;
            }
            if (cfg.OpacityPercent < 0 || cfg.OpacityPercent > 100)
            {
                cfg.OpacityPercent = 90;
            }
            if (cfg.Boxes == null)
            {
                cfg.Boxes = new List<FenceBoxConfig>();
            }
            foreach (FenceBoxConfig box in cfg.Boxes)
            {
                if (string.IsNullOrEmpty(box.Id))
                {
                    box.Id = Guid.NewGuid().ToString("N");
                }
                if (string.IsNullOrEmpty(box.Title))
                {
                    box.Title = "未命名";
                }
                if (box.LayoutMode != LayoutModeNames.Grid && box.LayoutMode != LayoutModeNames.Free)
                {
                    box.LayoutMode = LayoutModeNames.Grid;
                }
                if (box.Width < 180)
                {
                    box.Width = 280;
                }
                if (box.Height < 120)
                {
                    box.Height = 260;
                }
                if (box.Items == null)
                {
                    box.Items = new List<FenceItemConfig>();
                }
            }
        }

        public static AppConfig CreateDefault()
        {
            Rectangle wa = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1280, 720);

            int boxW = Math.Min(360, Math.Max(260, wa.Width / 4));
            int boxH = Math.Min(340, Math.Max(240, (wa.Height - 96) / 2));
            int margin = 24;
            int rightX = Math.Max(wa.Left + margin, wa.Right - boxW - margin);

            AppConfig cfg = new AppConfig();
            cfg.Boxes.Add(new FenceBoxConfig
            {
                Title = "常用软件",
                X = rightX,
                Y = wa.Top + margin,
                Width = boxW,
                Height = boxH,
                LayoutMode = LayoutModeNames.Grid
            });
            cfg.Boxes.Add(new FenceBoxConfig
            {
                Title = "工作文件",
                X = rightX,
                Y = wa.Top + margin + boxH + 16,
                Width = boxW,
                Height = boxH,
                LayoutMode = LayoutModeNames.Grid
            });
            return cfg;
        }
    }
}
