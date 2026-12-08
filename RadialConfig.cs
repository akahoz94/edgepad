using System;
using System.Collections.Generic;

namespace EdgePad
{
    /// <summary>圆盘菜单单个扇区或二级子项。</summary>
    public sealed class RadialItem
    {
        public string Label { get; set; } = "";
        public ActionSpec Action { get; set; } = Actions.None();
        public List<RadialItem> Children { get; set; } = new List<RadialItem>();

        public bool HasAction
        {
            get
            {
                if (Action == null || !Action.Enabled) return false;
                if (string.IsNullOrEmpty(Action.Kind) || Action.Kind == "none") return false;
                if (Action.Kind == "topmost" || Action.Kind == "syslock" || Action.Kind == "middleclick"
                    || Action.Kind == "windowmax" || Action.Kind == "windowcycle"
                    || Action.Kind == "numpad" || Action.Kind == "videomode")
                    return true;
                return !string.IsNullOrEmpty(Action.Value);
            }
        }

        public bool HasChildren
        {
            get { return Children != null && Children.Count > 0; }
        }

        public bool IsEmpty
        {
            get { return string.IsNullOrWhiteSpace(Label) && !HasAction && !HasChildren; }
        }

        public RadialItem Clone()
        {
            var copy = new RadialItem
            {
                Label = Label ?? "",
                Action = Action != null ? Action.Clone() : Actions.None(),
                Children = new List<RadialItem>()
            };
            if (Children != null)
            {
                foreach (var c in Children)
                    if (c != null) copy.Children.Add(c.Clone());
            }
            return copy;
        }
    }

    /// <summary>圆盘配置方案（通用或单个应用级覆盖）。</summary>
    public sealed class RadialProfile
    {
        public const int SectorCount = 8;

        public string Id { get; set; } = "global";
        public string Name { get; set; } = "通用";
        public bool Enabled { get; set; } = true;
        public List<string> Processes { get; set; } = new List<string>();
        public List<string> TitleKeywords { get; set; } = new List<string>();
        public List<RadialItem> Sectors { get; set; } = new List<RadialItem>();

        public void EnsureSectors()
        {
            if (Sectors == null) Sectors = new List<RadialItem>();
            while (Sectors.Count < SectorCount) Sectors.Add(new RadialItem());
            if (Sectors.Count > SectorCount) Sectors.RemoveRange(SectorCount, Sectors.Count - SectorCount);
            for (int i = 0; i < SectorCount; i++)
            {
                if (Sectors[i] == null) Sectors[i] = new RadialItem();
                if (Sectors[i].Action == null) Sectors[i].Action = Actions.None();
                if (Sectors[i].Children == null) Sectors[i].Children = new List<RadialItem>();
            }
        }

        public RadialProfile Clone()
        {
            EnsureSectors();
            var p = new RadialProfile
            {
                Id = Id ?? "",
                Name = Name ?? "",
                Enabled = Enabled,
                Processes = Processes != null ? new List<string>(Processes) : new List<string>(),
                TitleKeywords = TitleKeywords != null ? new List<string>(TitleKeywords) : new List<string>(),
                Sectors = new List<RadialItem>(SectorCount)
            };
            foreach (var s in Sectors) p.Sectors.Add(s != null ? s.Clone() : new RadialItem());
            return p;
        }
    }

    /// <summary>运行期解析后的扇区（已做槽位级继承）。</summary>
    public sealed class ResolvedRadialSector
    {
        public int Index;
        public RadialItem Item;
        public bool Inherited;
    }

    /// <summary>运行期解析后的完整圆盘菜单。</summary>
    public sealed class ResolvedRadialMenu
    {
        public string ProfileId;
        public string ProfileName;
        public string ProcessName;
        public ResolvedRadialSector[] Sectors = new ResolvedRadialSector[RadialProfile.SectorCount];
    }

    /// <summary>圆盘菜单总配置（序列化至 settings.json）。</summary>
    public sealed class RadialSettings
    {
        public bool Enabled { get; set; } = true;
        public int HoldMs { get; set; } = 400;                 // 底边缘单指静止长按呼出时间（ms）
        public bool TwoFingerOnly { get; set; }                // 仅在第二指落板时呼出（禁用单指定时长按，彻底零冲突）
        public bool PopupAtCursor { get; set; } = true;        // true=跟随鼠标光标中心弹出，false=屏幕居中
        public bool AutoCloseOnRelease { get; set; }           // false=食指松手执行后保持打开（可连发），true=执行一次即收起
        public bool DisableInVideoMode { get; set; }           // 视频模式下是否禁用圆盘
        public double InnerRadius { get; set; } = 0.04;        // 中心死区半径（归一化）
        public double OuterRadius { get; set; } = 0.14;        // 二级外环展开半径（归一化）
        public RadialProfile Global { get; set; }
        public List<RadialProfile> Apps { get; set; } = new List<RadialProfile>();

        public static readonly string[] DirectionNames = new string[]
        {
            "正上 (12点)", "右上 (1:30)", "正右 (3点)", "右下 (4:30)",
            "正下 (6点)",  "左下 (7:30)", "正左 (9点)", "左上 (10:30)"
        };

        public static readonly string[] DirectionShortNames = new string[]
        {
            "正上", "右上", "正右", "右下", "正下", "左下", "正左", "左上"
        };

        public void EnsureValid()
        {
            if (HoldMs < 150) HoldMs = 150;
            if (HoldMs > 800) HoldMs = 800;
            if (double.IsNaN(InnerRadius) || InnerRadius < 0.015) InnerRadius = 0.04;
            if (InnerRadius > 0.10) InnerRadius = 0.10;
            if (double.IsNaN(OuterRadius) || OuterRadius < InnerRadius + 0.05) OuterRadius = 0.14;
            if (OuterRadius > 0.30) OuterRadius = 0.30;

            if (Global == null) Global = CreateDefaultGlobal();
            Global.EnsureSectors();
            if (Apps == null) Apps = CreateDefaultApps();
            foreach (var app in Apps)
            {
                if (app != null) app.EnsureSectors();
            }
        }

        public RadialSettings Clone()
        {
            EnsureValid();
            var copy = new RadialSettings
            {
                Enabled = Enabled,
                HoldMs = HoldMs,
                TwoFingerOnly = TwoFingerOnly,
                PopupAtCursor = PopupAtCursor,
                AutoCloseOnRelease = AutoCloseOnRelease,
                DisableInVideoMode = DisableInVideoMode,
                InnerRadius = InnerRadius,
                OuterRadius = OuterRadius,
                Global = Global.Clone(),
                Apps = new List<RadialProfile>()
            };
            foreach (var a in Apps)
                if (a != null) copy.Apps.Add(a.Clone());
            return copy;
        }

        /// <summary>
        /// 按前台进程名 + 窗口标题匹配生效的圆盘配置，并执行「应用级优先 + 槽位级继承」。
        /// </summary>
        public ResolvedRadialMenu ResolveFor(string processName, string windowTitle)
        {
            EnsureValid();
            string proc = ForegroundApp.ResolveEffectiveProcess(processName, windowTitle);
            string title = windowTitle ?? "";

            RadialProfile matched = null;
            int bestScore = 0;

            if (!string.IsNullOrEmpty(proc) && Apps != null)
            {
                foreach (var app in Apps)
                {
                    if (app == null || !app.Enabled) continue;
                    bool procHit = false;
                    if (app.Processes != null)
                    {
                        foreach (var p in app.Processes)
                        {
                            string np = ForegroundApp.NormalizeProc(p);
                            if (!string.IsNullOrEmpty(np) && np == proc) { procHit = true; break; }
                        }
                    }
                    if (!procHit) continue;

                    bool hasTitleRules = app.TitleKeywords != null && app.TitleKeywords.Count > 0;
                    if (hasTitleRules)
                    {
                        bool titleHit = false;
                        foreach (var kw in app.TitleKeywords)
                        {
                            if (!string.IsNullOrWhiteSpace(kw)
                                && title.IndexOf(kw.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                titleHit = true;
                                break;
                            }
                        }
                        if (!titleHit) continue;
                        if (bestScore < 2) { bestScore = 2; matched = app; }
                    }
                    else
                    {
                        if (bestScore < 1) { bestScore = 1; matched = app; }
                    }
                }
            }

            var resolved = new ResolvedRadialMenu
            {
                ProfileId = matched != null ? matched.Id : Global.Id,
                ProfileName = matched != null ? matched.Name : Global.Name,
                ProcessName = proc
            };

            for (int i = 0; i < RadialProfile.SectorCount; i++)
            {
                RadialItem appItem = matched != null ? matched.Sectors[i] : null;
                RadialItem globalItem = Global.Sectors[i];

                if (appItem != null && !appItem.IsEmpty)
                {
                    resolved.Sectors[i] = new ResolvedRadialSector
                    {
                        Index = i,
                        Item = appItem,
                        Inherited = false
                    };
                }
                else
                {
                    resolved.Sectors[i] = new ResolvedRadialSector
                    {
                        Index = i,
                        Item = globalItem,
                        Inherited = matched != null
                    };
                }
            }

            return resolved;
        }

        public static RadialSettings CreateDefault()
        {
            return new RadialSettings
            {
                Enabled = true,
                HoldMs = 400,
                TwoFingerOnly = false,
                PopupAtCursor = true,
                AutoCloseOnRelease = false,
                DisableInVideoMode = false,
                InnerRadius = 0.04,
                OuterRadius = 0.14,
                Global = CreateDefaultGlobal(),
                Apps = CreateDefaultApps()
            };
        }

        private static RadialItem Keys(string label, string chord, params RadialItem[] children)
        {
            var item = new RadialItem
            {
                Label = label,
                Action = new ActionSpec { Kind = "keys", Value = chord, Display = label + " (" + chord + ")", Enabled = true }
            };
            if (children != null && children.Length > 0) item.Children.AddRange(children);
            return item;
        }

        private static RadialItem Seq(string label, string sequence, params RadialItem[] children)
        {
            var item = new RadialItem
            {
                Label = label,
                Action = new ActionSpec { Kind = "keyseq", Value = sequence, Display = label + " (" + sequence + ")", Enabled = true }
            };
            if (children != null && children.Length > 0) item.Children.AddRange(children);
            return item;
        }

        private static RadialItem Special(string label, string kind, string val = "", params RadialItem[] children)
        {
            var item = new RadialItem
            {
                Label = label,
                Action = new ActionSpec { Kind = kind, Value = val, Display = label, Enabled = true }
            };
            if (children != null && children.Length > 0) item.Children.AddRange(children);
            return item;
        }

        private static RadialItem Group(string label, params RadialItem[] children)
        {
            var item = new RadialItem
            {
                Label = label,
                Action = Actions.None()
            };
            if (children != null && children.Length > 0) item.Children.AddRange(children);
            return item;
        }

        private static RadialItem Empty()
        {
            return new RadialItem { Label = "", Action = Actions.None() };
        }

        public static RadialProfile CreateDefaultGlobal()
        {
            var p = new RadialProfile
            {
                Id = "global",
                Name = "通用",
                Enabled = true,
                Sectors = new List<RadialItem>
                {
                    // 0 正上 (12点)
                    Keys("复制", "Ctrl+C",
                        Keys("剪切", "Ctrl+X"),
                        Keys("全选", "Ctrl+A"),
                        Keys("纯文本粘贴", "Ctrl+Shift+V")),

                    // 1 右上 (1:30)
                    Keys("粘贴", "Ctrl+V",
                        Keys("剪贴板", "Win+V"),
                        Keys("表情", "Win+.")),

                    // 2 正右 (3点)
                    Group("窗口",
                        Keys("左半屏", "Win+Left"),
                        Keys("右半屏", "Win+Right"),
                        Special("最大化", "windowmax"),
                        Special("置顶", "topmost")),

                    // 3 右下 (4:30)
                    Keys("关闭", "Ctrl+W",
                        Keys("关闭程序", "Alt+F4"),
                        Keys("最小化", "Win+Down")),

                    // 4 正下 (6点)
                    Keys("撤销", "Ctrl+Z",
                        Keys("重做", "Ctrl+Y"),
                        Keys("保存", "Ctrl+S")),

                    // 5 左下 (7:30)
                    Keys("截图", "Win+Shift+S",
                        Keys("窗口截图", "Alt+PrintScreen"),
                        Keys("全屏截图", "Ctrl+PrintScreen"),
                        Special("锁屏", "syslock")),

                    // 6 正左 (9点)
                    Keys("切换", "Alt+Tab",
                        Keys("任务视图", "Win+Tab"),
                        Keys("显示桌面", "Win+D")),

                    // 7 左上 (10:30)
                    Group("工具",
                        Keys("查找", "Ctrl+F"),
                        Keys("系统搜索", "Win+S"),
                        Special("小键盘", "numpad", "toggle"),
                        Special("视频模式", "videomode", "toggle"))
                }
            };
            p.EnsureSectors();
            return p;
        }

        public static List<RadialProfile> CreateDefaultApps()
        {
            var list = new List<RadialProfile>
            {
                // 浏览器 (Chrome / Edge / Firefox / ...)
                new RadialProfile
                {
                    Id = "browser",
                    Name = "浏览器",
                    Enabled = true,
                    Processes = new List<string> { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "360chrome", "qqbrowser" },
                    Sectors = new List<RadialItem>
                    {
                        Keys("新建标签", "Ctrl+T",
                            Keys("无痕窗口", "Ctrl+Shift+N"),
                            Keys("收藏书签", "Ctrl+D")),
                        Keys("恢复标签", "Ctrl+Shift+T"),
                        Keys("下个标签", "Ctrl+Tab"),
                        Keys("关闭标签", "Ctrl+W"),
                        Keys("刷新", "Ctrl+R",
                            Keys("强制刷新", "Ctrl+Shift+R"),
                            Keys("开发者", "F12")),
                        Seq("复制网址", "Ctrl+L;Ctrl+C"),
                        Keys("上个标签", "Ctrl+Shift+Tab"),
                        Keys("地址栏", "Ctrl+L",
                            Keys("历史记录", "Ctrl+H"),
                            Keys("下载内容", "Ctrl+J"))
                    }
                },

                // Excel
                new RadialProfile
                {
                    Id = "excel",
                    Name = "Excel",
                    Enabled = true,
                    Processes = new List<string> { "excel", "et" },
                    Sectors = new List<RadialItem>
                    {
                        Keys("粘贴数值", "Ctrl+Alt+V",
                            Keys("复制", "Ctrl+C"),
                            Keys("粘贴", "Ctrl+V")),
                        Keys("插入行", "Ctrl+Shift+=",
                            Keys("插入行", "Ctrl+Shift+="),
                            Keys("删除行", "Ctrl+-")),
                        Keys("筛选开关", "Ctrl+Shift+L"),
                        Keys("自动求和", "Alt+="),
                        Empty(), // 留空自动继承通用：撤销 / 重做 / 保存
                        Keys("单元格格式", "Ctrl+1"),
                        Keys("上工作表", "Ctrl+PgUp",
                            Keys("下工作表", "Ctrl+PgDn")),
                        Keys("查找替换", "Ctrl+H")
                    }
                },

                // PowerPoint
                new RadialProfile
                {
                    Id = "powerpoint",
                    Name = "PowerPoint",
                    Enabled = true,
                    Processes = new List<string> { "powerpnt", "wpp" },
                    Sectors = new List<RadialItem>
                    {
                        Group("对齐",
                            Seq("水平居中", "Alt+H;G;A;C"),
                            Seq("左对齐", "Alt+H;G;A;L"),
                            Seq("顶端对齐", "Alt+H;G;A;T"),
                            Seq("横向分布", "Alt+H;G;A;H")),
                        Keys("组合", "Ctrl+G",
                            Keys("取消组合", "Ctrl+Shift+G")),
                        Keys("当前放映", "Shift+F5",
                            Keys("从头放映", "F5"),
                            Keys("退出放映", "Esc")),
                        Keys("复制页", "Ctrl+D"),
                        Empty(), // 继承通用：撤销 / 重做 / 保存
                        Group("层级",
                            Keys("置于顶层", "Ctrl+Shift+]"),
                            Keys("置于底层", "Ctrl+Shift+["),
                            Keys("上移一层", "Ctrl+]"),
                            Keys("下移一层", "Ctrl+[")),
                        Keys("上一页", "PgUp",
                            Keys("下一页", "PgDn")),
                        Keys("新建页", "Ctrl+M",
                            Keys("网格线", "Shift+F9"),
                            Keys("查找", "Ctrl+F"))
                    }
                },

                // Word
                new RadialProfile
                {
                    Id = "word",
                    Name = "Word",
                    Enabled = true,
                    Processes = new List<string> { "winword", "wps", "wpswriter" },
                    Sectors = new List<RadialItem>
                    {
                        Keys("格式刷", "Ctrl+Shift+C",
                            Keys("粘贴格式", "Ctrl+Shift+V"),
                            Keys("正文样式", "Ctrl+Shift+N")),
                        Keys("粘贴格式", "Ctrl+Shift+V"),
                        Group("样式",
                            Keys("标题 1", "Ctrl+Alt+1"),
                            Keys("标题 2", "Ctrl+Alt+2"),
                            Keys("标题 3", "Ctrl+Alt+3"),
                            Keys("正文", "Ctrl+Shift+N")),
                        Keys("插入批注", "Ctrl+Alt+M"),
                        Empty(), // 继承通用：撤销 / 重做 / 保存
                        Keys("格式标记", "Ctrl+Shift+8"),
                        Keys("导航查找", "Ctrl+F"),
                        Keys("修订开关", "Ctrl+Shift+E")
                    }
                },

                // VS Code / Cursor
                new RadialProfile
                {
                    Id = "vscode",
                    Name = "VS Code",
                    Enabled = true,
                    Processes = new List<string> { "code", "cursor" },
                    Sectors = new List<RadialItem>
                    {
                        Keys("命令面板", "Ctrl+Shift+P",
                            Keys("快速打开", "Ctrl+P"),
                            Keys("符号跳转", "Ctrl+Shift+O")),
                        Keys("重命名", "F2",
                            Keys("快速修复", "Ctrl+.")),
                        Keys("跳转定义", "F12",
                            Keys("查找引用", "Shift+F12")),
                        Keys("格式化", "Shift+Alt+F",
                            Keys("行注释", "Ctrl+/")),
                        Empty(), // 继承通用：撤销 / 重做 / 保存
                        Keys("终端开关", "Ctrl+`",
                            Keys("侧边栏", "Ctrl+B")),
                        Keys("返回光标", "Alt+Left",
                            Keys("前进光标", "Alt+Right")),
                        Keys("全局搜索", "Ctrl+Shift+F")
                    }
                }
            };

            foreach (var a in list) a.EnsureSectors();
            return list;
        }
    }
}
