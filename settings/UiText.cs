namespace KPSOverlaySettings
{
    internal static class UiText
    {
        // === 通用标题、操作与共享标签 ===
        /// <summary>设置窗口标题</summary>
        public const string AppTitle = "KPS Overlay";
        /// <summary>消息框标题</summary>
        public const string DialogTitle = "KPS Overlay 设置";
        /// <summary>程序集说明</summary>
        public const string Description = "KPS Overlay 设置与悬浮窗";
        public const string Accept = "确定";
        public const string Cancel = "取消";
        public const string Default = "默认";
        public const string Optional = "可留空";
        public const string Adaptive = "自适应";
        public const string Yes = "是";
        public const string No = "否";
        public const string Delete = "删除";
        public const string MoveUp = "↑ 上移";
        public const string MoveDown = "↓ 下移";
        public const string DisplayContent = "显示内容";
        public const string Dimensions = "尺寸配置";
        public const string FontName = "字体名称";
        public const string BorderColor = "边框颜色";
        public const string Trails = "按键轨迹条配置";
        public const string TrailsModule = "按键轨迹条";
        public const string KeyBoxes = "按键框";
        public const string KpsStats = "KPS 统计设置";
        public const string KpsStatsModule = "KPS 统计";
        public const string KpsGraph = "KPS 曲线";
        public const string StatItems = "统计项目";
        public const string StatRule = "刷新与计算";
        public const string LiveKps = "实时 KPS";
        public const string PeakKps = "最高 KPS";
        public const string PeakResetRun = "每局开始清零";
        public const string PeakResetStartup = "本次启动内保留";
        public const string PeakResetDaily = "每日零点清零";
        public const string AvgRunActive = "按本局有效时间";
        public const string AvgStartupActive = "按本次启动有效时间";
        public const string AvgStartupTotal = "按本次启动总时间";
        public const string AverageKps = "平均 KPS";
        public const string TotalCount = "累计按键次数";
        public const string SessionCount = "本局按键次数";
        public const string CurrentMode = "当前模式";
        public const string FitWindow = "适应窗口";

        // === 单键样式与按键轨迹 ===
        public const string LaneStyle = "单个按键设置";
        public const string LaneHint = "先选择按键。未单独设置的选项沿用模板样式。";
        public const string InheritWidth = "使用模板设定的按键宽度";
        public const string KeyLabel = "按键显示文字";
        public const string KeyWidth = "轨道宽度";
        public const string TrailColor = "轨迹条颜色";
        public const string KeyBackground = "松开时的背景";
        public const string PressedBackground = "按下时的背景";
        public const string KeyTextColor = "松开时的字色";
        public const string PressedTextColor = "按下时的字色";
        public const string ResetKey = "恢复模板";
        public const string ObsShowKeys = "输出 Overlay 源";
        public const string ShowCounts = "显示按键按下次数";
        public const string AlwaysShow = "一直显示";
        public const string WhenPressed = "仅按下时显示";
        public const string NeverShow = "不显示";
        public const string ShowBindings = "显示按键";
        public const string ShowTrails = "显示按键轨迹条";
        public const string FadeTrails = "轨迹条尾端淡出";
        public const string SquareKeys = "正方形按键框";
        public const string CanvasLeft = "左对齐";
        public const string CanvasCenter = "居中对齐";
        public const string CanvasRight = "右对齐";
        public const string KeyHeight = "按键框高度";
        public const string KeyGap = "轨道间距";
        public const string Scale = "缩放倍数";
        public const string KeyAlignment = "按键框对齐方式";
        public const string AlignmentHint = "单独输出按键轨迹时，画布与按键组等宽时，对齐方式不影响显示。";
        public const string Rise = "上升";
        public const string Fall = "下落";
        public const string Direction = "移动方向";
        public const string DisplayHeight = "高度";
        public const string Speed = "速度";
        public const string WidthRatio = "轨迹条宽度比例";
        public const string Radius = "圆角半径";
        public const string FadeLength = "淡出长度";
        public const string TrailStyle = "轨迹条颜色";
        public const string OverallSettings = "总体参数设置";
        public const string KeyBoxSettings = "按键框设置";
        public const string TrailSettings = "按键轨迹条设置";
        public const string BorderWidth = "边框粗细";
        public const string AutoIfBlank = "留空时自动";
        public const string KeyRadius = "按键框圆角";
        public const string TextSize = "文字大小";
        public const string CopyAppearance = "同步外观到其他模板";
        public const string CopyTargetTitle = "选择目标模板";
        public const string CopyTargetHint = "选择要将「{0}」的外观、尺寸与配色复制到的模板（键位绑定和单键样式保持不变）：";
        public const string SelectAll = "全选";
        public const string ClearSelection = "取消全选";
        public const string SelectAtLeastOneTemplate = "请至少选择一个目标模板。";
        public const string GraphSettings = "KPS 曲线设置";
        public const string DesktopBarsSettings = "按键轨迹条设置";
        public const string DesktopKeysSettings = "按键框设置";

        // === 按键样式工具提示 ===
        public const string BoxesTip = "隐藏按键框后，仍可单独显示按键绑定和按下次数。";
        public const string BindingsTip = "在对应的轨迹下显示绑定的按键，例如 D 或 Space。";
        public const string TrailsTip = "按住按键时会画出一条轨迹，按得越久，轨迹越长。";
        public const string CountsTip = "取消勾选只会隐藏次数，计数仍会继续。";
        public const string WidthTip = "每个键占用的默认宽度，单位为像素。";
        public const string HeightTip = "手动输入高度后，按键框将不再保持正方形。";
        public const string GapTip = "设为 0 时，各列紧贴，轨迹占满整列并使用直角。";
        public const string ScaleTip = "1 表示原大小。";
        public const string AlignmentTip = "单独输出按键轨迹时，如果画布比按键组宽，可以选择整组按键在画布中的对齐方式。";
        public const string DirectionTip = "选择轨迹上升或下落。";
        public const string DisplayHeightTip = "总高度包含轨迹、按键框和按下次数，单位为像素。";
        public const string SpeedTip = "轨迹每秒移动的像素数。";
        public const string RatioTip = "例如，0.8 表示轨迹占每列宽度的 80%。";
        public const string RadiusTip = "0 表示直角。";
        public const string FadeTip = "轨迹最先出现的一端会逐渐变透明。";
        public const string FadeLengthTip = "从轨迹前端开始，多少像素范围内需要淡出。";
        public const string TrailColorTip = "如果没有单独设置按下时的颜色，也会使用这个颜色。";
        public const string BorderColorTip = "按键外沿的颜色。";
        public const string KeyBackgroundTip = "未按时框内的颜色。";
        public const string PressedBackgroundTip = "按住时框内的颜色。";
        public const string KeyTextTip = "未按时键名的颜色。";
        public const string PressedTextTip = "按住时键名的颜色。";
        public const string BorderWidthTip = "输入边框宽度（像素）。留空时自动调整，填 0 可隐藏边框。";
        public const string KeyRadiusTip = "数值越大，框角越圆。";
        public const string FontTip = "输入本机已安装的字体名称。留空时使用默认字体。";
        public const string FontSizeTip = "填 0 时，字号会随按键宽度自动调整。";
        public const string KeyLabelTip = "留空时显示实际绑定的按键。修改这里的文字不会改变键位。";
        public const string LaneWidthTip = "仅调整当前按键的宽度。";
        public const string LaneColorTip = "只改变这个键的颜色。点击 × 恢复模板颜色。";

        // === 外观同步与单键选择 ===
        public const string OnlyTemplate = "当前只有一个模板。";
        public const string ConfirmCopy = "确定把「{0}」的外观、尺寸与配色复制到其他所有模板吗？\n（各模板的键位绑定和单键样式会保留不变）";
        public const string AppearanceCopied = "已将「{0}」的外观同步到其他 {1} 个模板";
        public const string SelectKey = "请选择按键";
        public const string LaneCaption = "第 {0} 轨  {1}";

        // === 背景图片 ===
        public const string PickBackground = "选择背景图片";
        public const string ImageFilter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp";
        public const string InvalidImage = "无法打开图片，请选择有效的 PNG、JPEG 或 BMP 文件。";
        public const string BackgroundImage = "背景图片";

        // === 键位绑定 ===
        public const string ManualKeys = "手动键位";
        public const string Rebind = "重新绑定";
        public const string RebindAccessible = "{0} 重新绑定";
        public const string KeyCount = "{0} 键";
        public const string KeyAccessible = "{0} 第 {1} 键 {2}";
        public const string CancelCapture = "取消录制";
        /// <summary>批量录制提示</summary>
        public const string CaptureBatch = "请按下第 {0} / {1} 个键，全部按完后自动保存。按 Esc 取消。";
        /// <summary>单键录制提示</summary>
        public const string CaptureKey = "请按下第 {0} 列的新按键。按 Esc 取消。";
        public const string UnsupportedKey = "不支持此按键，请重试或按 Esc。";
        public const string DuplicateBinding = "{0} 已用于第 {1} 列，请换一个键或按 Esc。";

        // === 配置导入与保存 ===
        public const string JsonOpenFilter = "JSON 配置 (*.json)|*.json";
        public const string ImportFailed = "导入失败";
        public const string JsonSaveFilter = "JSON 配置 (*.json)|*.json|所有文件 (*.*)|*.*";
        public const string Exported = "已导出配置到 {0}";
        public const string SaveError = "保存失败：{0}";
        public const string AutoSaved = "已自动保存";
        public const string ConfigSaved = "已保存配置";
        public const string BackupSaved = "已保存配置 · 上一版本已备份至 config.json.bak";
        public const string SaveFailed = "保存失败";
        public const string DiscardChanges = "保存失败。放弃未保存的改动并退出？";
        public const string Saving = "保存中…";
        public const string Saved = "已保存";

        // === 折叠分组与颜色选择 ===
        public const string ToggleGroup = "{0} 展开或收起";
        public const string Expand = "展开  ▾";
        public const string Collapse = "收起  ▴";
        public const string ChooseColor = "选择颜色";
        public const string HexCode = "十六进制色号";
        public const string SystemPalette = "打开系统调色盘";
        public const string CommonColors = "常用色";
        public const string FavoriteColors = "收藏颜色（左键选取，右键删除）";
        public const string AddFavorite = "＋ 收藏当前颜色";
        public const string AlreadyFavorite = "{0} 已在收藏中";
        public const string FavoriteAdded = "已收藏 {0}（所有模板通用）";
        public const string NoFavorites = "暂无收藏颜色！把现在正在用的颜色加进去";
        public const string FavoriteRemoved = "已移除收藏颜色";

        // === 启动与配置校验 ===
        public const string StartupError = "编辑器启动失败：{0}{1}";
        public const string InvalidRoot = "config.json 根节点不是对象。";
        public const string CreateTemplateFirst = "请先创建一个模板。";
        public const string InvalidTemplate = "模板 {0} 不是对象。";
        public const string EmptyTemplate = "模板 {0} 没有按键。";
        public const string InvalidKeyType = "模板 {0} 含有非字符串键名。";
        public const string UnknownKey = "模板 {0}：未知键名「{1}」。";
        public const string DuplicateKey = "模板 {0}：键「{1}」重复。";
        public const string InvalidAlignment = "模板 {0}：align 必须是 left/center/right。";
        public const string MissingDefault = "找不到默认模板，请在左侧重新设置默认模板。";

        // === 历史导出 ===
        public const string CsvHeader = "日期,按下总数";

        // === 桌面悬浮窗 ===
        public const string CloseOverlay = "关闭悬浮窗";
        public const string OpenOverlay = "打开悬浮窗";
        public const string Unlock = "解锁位置";
        public const string Lock = "开启鼠标穿透";
        public const string Unpin = "取消置顶";
        public const string AlwaysOnTop = "置顶窗口";
        public const string OverlaySwitch = "悬浮窗：{0}";
        public const string On = "开";
        public const string Off = "关";
        /// <summary>悬浮窗锁定和置顶状态</summary>
        public const string OverlayStatus = "当前状态：已开启（{0} · {1}）";
        public const string Locked = "已锁定";
        public const string Unlocked = "未锁定";
        public const string Pinned = "置顶";
        public const string Unpinned = "未置顶";
        public const string OverlayOff = "当前状态：未开启";
        public const string OverlayOpened = "已打开桌面悬浮窗";
        public const string OverlayClosed = "已关闭桌面悬浮窗";
        public const string OverlayUnchanged = "悬浮窗状态未改变，请重试";
        public const string WindowControls = "悬浮窗大小";
        public const string WindowHint = "用滚轮缩放。锁定后，点击会传给下方的窗口。";
        public const string CenterWindow = "移到屏幕中央";
        public const string PositionRestored = "悬浮窗未打开，已恢复默认位置";
        public const string OpenOverlayFirst = "请先打开桌面悬浮窗";
        public const string OverlaySize = "悬浮窗缩放";
        public const string FontSize = "字号";
        public const string AutoColumns = "自动（4 项起分两列）";
        public const string SingleRow = "单行横向";
        public const string TwoColumns = "两列网格";
        public const string Arrangement = "排版方式";
        public const string ResetArrangement = "恢复默认排版";
        public const string GraphAndKeys = "kps历史曲线设置";
        public const string GraphDuration = "kps历史曲线时间";
        public const string Seconds = "秒";
        public const string ThirtySeconds = "30秒";
        public const string Minutes = "{0}分钟";
        public const string GraphPixelHeight = "kps历史曲线高度";
        public const string ShowBoxCounts = "在按键框内显示每个键的按下次数";
        public const string OverlayLayout = "悬浮窗显示配置";
        public const string LayoutHint = "勾选要显示的内容，用上下箭头调整顺序。";
        public const string ModuleGap = "模块间距";
        public const string ClassicKps = "经典 KPS";
        public const string ShowAll = "全部显示";
        public const string StatsOnly = "仅统计";
        public const string TrailHeight = "overlay高度";
        public const string Opacity = "不透明度";
        public const string OverlaySaveError = "无法保存悬浮窗设置：{0}";
        public const string OverlayPreview = "桌面悬浮窗预览";
        public const string Simulate = "模拟按键";
        public const string PreviewSummary = "{0}×{1} · 缩放 {2}% · 不透明度 {3}%";

        // === 设置窗口外观 ===
        public const string BackgroundUnavailable = "背景图片不可用，已使用底色。";
        public const string EditorAppearance = "设置窗口外观";
        public const string EditorHint = "这里仅修改设置窗口。要更改悬浮窗，请打开「悬浮窗」页。";
        public const string Accent = "主题色";
        public const string WindowBackground = "窗口底色";
        public const string ChooseImage = "选择图片…";
        public const string Remove = "移除";
        public const string ImageOpacity = "图片不透明度";
        public const string RestoreDefaults = "恢复默认";
        public const string SaveAppearance = "保存外观";
        public const string NoBackground = "未设置背景图";
        public const string AppearanceSaveFailed = "外观保存失败";

        // === 游戏模式绑定 ===
        public const string InvalidBindings = "模式绑定格式错误。";
        public const string InvalidRoute = "{0} 的模板无效。";
        public const string RouteKeysInvalid = "{0} 含有未知或重复按键。";
        public const string RouteOccupied = "{0} 已绑定「{1}」。请先在该模板取消勾选。";
        public const string ApplicableModes = "应用模式";

        // === 历史统计 ===
        public const string HistoryHint = "每日记录包含所有绑定键的按下次数。游戏累计次数只在 tosu 确认正在游玩或允许离线计数时增加，且包含启用每日记录前的次数。";
        public const string ThisWeek = "本周";
        public const string LastWeek = "上周";
        public const string ThisMonth = "本月";
        public const string AllTime = "全部时间";
        public const string CustomRange = "自定义范围";
        public const string Refresh = "刷新";
        public const string ExportCsv = "导出 CSV";
        public const string StartDate = "开始日期";
        public const string EndDate = "结束日期";
        public const string RangeStart = "开始";
        public const string RangeEnd = "— 结束";
        public const string RangeTotal = "总数";
        public const string DailyAverage = "每日平均次数";
        public const string DailyPeak = "单日最多次数";
        public const string DailyTotal = "每日记录合计";
        public const string Trend = "统计历史";
        public const string DateHeader = "日期";
        public const string PeakRatio = "占最高单日的比例";
        public const string PressCount = "按下总数";
        public const string DailyDetails = "历史统计";
        public const string HistoryError = "无法读取历史统计，请刷新重试。";
        public const string LifetimeCount = "游戏累计次数：{0}";
        public const string NoPeak = "峰值 —";
        public const string Peak = "峰值 {0:N0} · {1:MM-dd}";
        public const string RecordDays = "共 {0} 天有记录";
        public const string CsvFilter = "CSV 文件 (*.csv)|*.csv";
        public const string ExportFailed = "导出失败";
        public const string EmptyHistory = "所选时间段暂无按键记录";
        public const string HundredMillion = "{0}亿";
        public const string TenThousand = "{0}万";
        /// <summary>趋势图悬停提示</summary>
        public const string HistoryPoint = "{0} 周{1}\n{2} 次";
        public const string Weekdays = "日一二三四五六";

        // === 通用与顶部栏 ===
        /// <summary>读取配置失败提示</summary>
        public const string ConfigReadError = "读取 config.json 失败，将以空白配置打开：{0}{1}";
        public const string CaptureStatus = "● 请按下要绑定的键，按 Esc 取消";
        public const string DemoStatus = "● 自动演示中";
        public const string InputStatus = "● 按 Esc 结束输入并继续测试按键";
        public const string LiveStatus = "● 正在接收主程序的实时数据";
        public const string TestStatus = "按下对应按键查看效果";
        public const string Connecting = "正在连接主程序…";
        public const string ReconnectHint = "点击重新连接 tosu";
        public const string LiveConfig = "配置";
        public const string History = "历史统计";
        public const string Undo = "撤销";
        public const string ConfigMenu = "导出配置";
        public const string ImportConfig = "导入配置文件";
        public const string ExportConfig = "导出配置文件";
        public const string QuickOverlayOff = "悬浮窗：关";
        /// <summary>顶部快捷操作说明</summary>
        public const string EditorShortcuts = "Ctrl + Z 撤销";
        public const string BindingsTab = "应用模式与键位绑定";
        public const string TrailsTab = "Overlay设置";
        public const string ObsTab = "OBS 源设置";
        public const string OverlayTab = "悬浮窗设置";

        // === OBS 源输出与游戏联动 ===
        public const string NothingVisible = "当前没有可见内容";
        public const string ContentSize = "内容大小  {0} × {1}{2}";
        public const string Clipped = "   部分内容超出画布";
        public const string NoCrop = "没有可见内容，画布保持不变。";
        public const string CannotCrop = "内容已超出画布。请先调整位置或扩大画布，裁剪空白时无法扩大画布。";
        public const string Cropped = "已裁去当前模板的外围空白，画布为 {0} × {1}。";
        public const string CopyUrl = "复制源地址";
        public const string CropCanvas = "裁掉画布空白";
        public const string FitContent = "自适应大小";
        public const string ResolutionWidth = "分辨率（宽）";
        public const string ResolutionHeight = "分辨率（高）";
        public const string WidthPixels = "分辨率宽度（像素）";
        public const string HeightPixels = "分辨率高度（像素）";
        public const string SeparateSources = "两个独立源";
        public const string CombineSources = "合并为一个源";
        public const string CurrentTemplateOnly = "让这个 OBS 源只显示当前模板";
        public const string CopyAgainHint = "勾选后请重新复制地址。游戏切换到其他模板时，这个源会隐藏。";
        public const string SourceHint = "在 OBS 浏览器源中粘贴地址，填入下方分辨率的宽度和高度（像素）。";
        public const string KeysSource = "Overlay";
        public const string ObsKeysSource = "Overlay 源";
        public const string StatsSource = "KPS 统计源";
        public const string CombinedSource = "合并源";
        public const string CombinedLayout = "合并源布局";
        public const string DragHint = "拖动预览或输入坐标。原点在画布左上角。";
        public const string KeysAbove = "轨迹在上，KPS 在下";
        public const string KeysLeft = "轨迹在左，KPS 在右";
        public const string StatsAbove = "KPS 在上，轨迹在下";
        public const string StatsLeft = "KPS 在左，轨迹在右";
        public const string ManualLayout = "手动布局";
        public const string ArrangementMode = "排列方式";
        public const string Gap = "间距";
        public const string TrailX = "轨迹 X";
        public const string TrailY = "轨迹 Y";
        public const string KeysOrigin = "轨迹移到左上角";
        public const string StatsOrigin = "统计栏移到左上角";
        public const string ResetLayout = "恢复默认布局";
        public const string CenterStats = "统计栏水平居中";
        public const string GameLink = "tosu 状态";
        public const string AutoSwitch = "通过 tosu 自动切换模板";
        public const string AutoSwitchHint = "关闭后将断开 tosu。你可以在左侧手动选择模板，设为自动切换的 OBS 源会同步更新。";
        public const string Reconnect = "重新连接 tosu";
        public const string Reconnecting = "正在重连 tosu…";
        public const string Unbound = "{0} 未绑定";
        public const string Standalone = "独立运行中（联动已关闭） · {0}";
        public const string Connected = "已连接 tosu · 自动跟随";
        public const string TosuMissing = "独立运行中（未检测到 tosu）";
        public const string ConnectionLost = "● 暂时无法连接主程序";
        public const string Offline = "○ 未连接tosu";
        public const string UrlCopied = "已复制源地址。OBS 浏览器源尺寸为 {0} × {1}。";
        /// <summary>复制失败提示及源地址</summary>
        public const string CopyError = "复制失败：{0}{1}{2}";

        // === 悬浮窗外观 ===
        public const string OverlayAppearance = "悬浮窗外观设置";
        public const string OverlayHint = "背景适用于整个悬浮窗，组件样式可以单独调整。";
        public const string HideFrame = "隐藏背景和边框";
        public const string ResetAppearance = "恢复默认外观";
        public const string Transparent = "透明";
        public const string Solid = "纯色";
        public const string Picture = "图片";
        public const string OuterBorder = "显示外边框";
        public const string ChooseBackground = "选择背景图片…";
        public const string RemoveImage = "移除图片";
        public const string WindowBackdrop = "窗口背景";
        public const string BackgroundColor = "背景颜色";
        public const string BackgroundOpacity = "背景不透明度";
        public const string EditModule = "调整组件";
        public const string ShowBackground = "显示背景";
        public const string ShowBorder = "显示边框";
        public const string Text = "文字";
        public const string ShowGrid = "显示网格";
        public const string ModuleBackground = "组件背景色";
        public const string TextColor = "文字颜色";
        public const string ContentColor = "内容颜色";
        public const string ResetModule = "恢复当前组件的默认样式";
        public const string MissingImage = "未找到图片，使用纯色背景";
        public const string ShowStatLabels = "显示统计项名称";
        public const string ShowTicks = "显示坐标刻度";
        public const string BarColor = "按键轨迹颜色";
        public const string PressedColor = "按下时的颜色";
        public const string ValueColor = "数值颜色";
        public const string CurveColor = "曲线颜色";
        public const string ValueColorHint = "数值颜色，默认跟随 KPS 分段配色";

        // === 悬浮窗显示与右键菜单 ===
        public const string Session = "本局";
        public const string Mode = "模式";
        public const string EmptyOverlay = "请在悬浮窗布局中勾选要显示的内容";
        public const string CustomLayout = "自定义布局";
        public const string KeysOnly = "仅按键";
        public const string KeysAndStats = "按键 + 统计";
        public const string ResetPosition = "重置位置到屏幕中央";
        public const string ResetZoom = "重置缩放";
        public const string LockThrough = "鼠标穿透";
        public const string OpenEditor = "打开设置窗口";

        // === 统计项目与实时预览 ===
        public const string Elapsed = "本局时长";
        public const string AverageHold = "平均按住时长";
        public const string LastHold = "上次按住时长";
        public const string CustomText = "自定义文字";
        public const string TextDefault = "文本";
        public const string SplitPreview = "{0}  ·  两个独立浏览器源，分别复制地址";
        public const string HiddenSource = "此源已隐藏";
        public const string DragPreview = "拖动轨迹或统计栏调整位置";
        public const string ZoomHint = "滚动鼠标滚轮缩放，拖动预览移动画面";
        public const string KeysArea = "按键区 ";
        public const string StatsArea = "统计区 ";
        public const string LivePreview = "预览";
        public const string AutoDemo = "自动演示";
        public const string ResetTest = "重置";
        public const string PopOut = "单独打开预览窗口";
        public const string TestHint = "● 按下绑定键即可测试";
        public const string PreviewTitle = "OBS 独立预览窗（可自由调整大小，滚轮缩放，直接按键测试）";

        // === KPS 统计 ===
        public const string ObsShowStats = "输出 KPS 统计源";
        public const string StatsBackground = "显示背景";
        public const string Horizontal = "横向单行";
        public const string Vertical = "纵向多行";
        public const string Left = "靠左";
        public const string Center = "居中";
        public const string Right = "靠右";
        public const string LiveGraph = "显示 KPS 曲线";
        public const string StatsKeys = "显示按键框";
        public const string GraphSeconds = "显示秒数";
        public const string GraphHeight = "曲线高度";
        public const string ResetDaily = "每日零点清零";
        public const string ResetOnStart = "不继承次数";
        public const string ResetOnPlay = "每局开始清零";
        public const string NeverReset = "不自动清零";
        public const string ResetHint = "此设置同时用于 OBS 和悬浮窗。清零不会删除历史统计。";
        public const string DurationTip = "选择曲线要显示最近多少秒的 KPS。";
        public const string GraphHeightTip = "设置曲线在统计栏中占用的高度，单位为像素。";
        public const string Add = "＋ 添加";
        public const string ShowItem = "显示选中的统计项";
        public const string Thousands = "每三位加一个逗号";
        public const string ThousandsTip = "大数字自动加逗号，如 1,234";
        public const string Prefix = "标签在前（如 KPS 12）";
        public const string Suffix = "标签在后（如 12 KPS）";
        public const string CustomLabel = "自定义标签";
        public const string LabelPosition = "标签位置";
        public const string StatsStyle = "字体设置";
        public const string Bold = "加粗";
        public const string Regular = "常规";
        public const string StatsWidth = "统计栏宽度";
        public const string StatsHeight = "统计栏高度";
        public const string FontScale = "字号缩放倍数";
        public const string ItemGap = "项目间距";
        public const string Orientation = "排列方向";
        public const string TextAlign = "文字对齐";
        public const string FontWeight = "文字粗细";
        public const string StrokeWidth = "描边宽度";
        public const string StrokeColor = "描边颜色";
        public const string DefaultTextColor = "默认文字颜色";
        public const string KpsAccent = "KPS 强调色";
        public const string ColorTiers = "KPS 分段配色";
        public const string AutoColor = "根据 KPS 数值自动切换颜色";
        public const string ThresholdMin = "KPS 下限";
        public const string ThresholdMax = "KPS 上限";
        public const string TierColor = "颜色";
        public const string SaveRule = "保存";
        public const string DeleteRule = "删除";
        public const string ResetRules = "恢复默认颜色";
        public const string ClearRules = "清空规则";
        public const string SuffixNote = "（标签在数字后）";
        public const string ThousandsNote = "（每三位加逗号）";
        public const string LabelSummary = "  ·  标签「{0}」";
        public const string NumberOnly = "  ·  只显示数字";
        public const string AtLeastKps = "KPS ≥ {0}";

        // === 模板管理 ===
        public const string TemplateList = "模板列表";
        public const string SetDefaultTemplate = "设为默认模板";
        public const string New = "＋ 新建";
        public const string MoveToEnd = "移到列表末尾";
        public const string InsertHere = "在此处插入模板";
        public const string CopyTemplate = "复制模板";
        public const string SetDefault = "设为默认";
        public const string Rename = "重命名";
        public const string DeleteTemplate = "删除模板";
        public const string ReorderHint = "拖动模板调整顺序。松开鼠标后，模板会移到紫线处。";
        public const string EnterName = "输入模板名称";
        public const string NameExists = "模板名称已存在。";
        public const string CurrentDefault = "当前默认模板";
        public const string NewTemplate = "新建模板";
        public const string TemplateExists = "模板「{0}」已存在，已切换到这个模板。";
        public const string KeepTemplate = "请至少保留一个模板。";
        /// <summary>删除模板确认提示</summary>
        public const string ConfirmDelete = "确定删除模板「{0}」？对应的模式会解除绑定，已录入的键位会保留。";

        // === 模式与状态格式 ===
        public const string RouteEmpty = "{0} 没有按键。";
        public const string LinkStatus = "{0} · {1}";

        // === 预览与数值格式 ===
        public const string PreviewDimensions = "{0}  ·  {1}  {2} × {3}  ·  {4}%";
        public const string PreviewPosition = "{0}    X {1}    Y {2}";
        public const string AreaSize = "{0}{1} × {2}";
        public const string SourceSize = "{0} × {1}";
        public const string HistorySpan = "{0} — {1}";
        public const string ManiaName = "Mania {0}K";
        public const string TierRange = "KPS {0} ~ {1}";
        public const string TierRangeInfinite = "KPS {0} ~ ∞";
        public const string TierInfinite = "无上限 (∞)";

        // === 通用标识与控件 ===
        public const string Product = "KPS Overlay";
        public const string KpsX = "KPS X";
        public const string KpsY = "KPS Y";
        public const string ShortKps = "KPS";
        public const string ShortMax = "MAX";
        public const string ShortAvg = "AVG";
        public const string ShortTotal = "TOTAL";
        public const string ShortTime = "TIME";
        public const string ShortTap = "TAP";
        public const string ShortHold = "HOLD";
        public const string StandardMode = "OSU!std";
        public const string TaikoMode = "OSU!taiko";
        public const string CatchMode = "OSU!catch";
        public const string StandardShort = "OSU!std";
        public const string TaikoShort = "OSU!taiko";
        public const string CatchShort = "OSU!catch";
        public const string ZoomReset = "100%";
        public const string ZoomOut = "−";
        public const string ZoomIn = "＋";
        public const string Up = "↑";
        public const string Down = "↓";
        public const string Pixels = "px";
    }
}
