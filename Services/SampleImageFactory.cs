using SkiaSharp;

namespace SasCodeHub.Services;

/// <summary>
/// Draws the demo output charts with SkiaSharp so a fresh install has realistic SAS output images in the document store
/// without shipping binary assets. The charts are generated once, on first launch.
/// </summary>
public static class SampleImageFactory
{
    private const int Width = 1200;
    private const int Height = 760;

    private static readonly SKColor Ink = SKColor.Parse("#1F2937");
    private static readonly SKColor Muted = SKColor.Parse("#6B7280");
    private static readonly SKColor Grid = SKColor.Parse("#E8EAF0");
    private static readonly SKColor Border = SKColor.Parse("#E2E5EE");
    private static readonly SKColor Paper = SKColor.Parse("#FFFFFF");
    private static readonly SKColor Page = SKColor.Parse("#F4F5F9");
    private static readonly SKColor Accent = SKColor.Parse("#6D5BD0");
    private static readonly SKColor AccentSoft = SKColor.Parse("#A79AF0");
    private static readonly SKColor Teal = SKColor.Parse("#0F9D8A");
    private static readonly SKColor Amber = SKColor.Parse("#E8A23A");
    private static readonly SKColor Red = SKColor.Parse("#D9534F");
    private static readonly SKColor Blue = SKColor.Parse("#3B82F6");
    private static readonly SKColor Green = SKColor.Parse("#16A36A");

    public static byte[] KaplanMeierCurves() => Run(b =>
    {
        b.Title("Kaplan-Meier 总生存期曲线", "REPORT-301 · 试验组 vs 对照组 · 中位随访 24.6 个月");

        const float left = 178, right = 1118, top = 176, bottom = 516;
        DrawAxes(b, left, right, top, bottom, 0, 36, 0, 1, 6, 0.25f, v => $"{v:0}");

        // y labels as percentages
        for (var i = 0; i <= 4; i++)
        {
            var v = i * 0.25f;
            b.Text($"{v * 100:0}%", left - 14, Y(v, 0, 1, top, bottom) + 5, 14, Muted, align: SKTextAlign.Right);
        }

        var control = new (float X, float Y)[] { (0, 1f), (4, .93f), (8, .86f), (12, .78f), (16, .72f), (20, .66f), (24, .62f), (30, .58f), (36, .55f) };
        var treatment = new (float X, float Y)[] { (0, 1f), (4, .97f), (8, .93f), (12, .88f), (16, .84f), (20, .80f), (24, .77f), (30, .74f), (36, .72f) };
        DrawStepCurve(b, treatment, left, right, top, bottom, 0, 36, 0, 1, Accent, 3.4f);
        DrawStepCurve(b, control, left, right, top, bottom, 0, 36, 0, 1, Amber, 3.4f);

        // Censor ticks
        foreach (var (mx, my) in new[] { (10f, .91f), (17f, .835f), (26f, .78f), (33f, .735f) })
        {
            b.Line(X(mx, 0, 36, left, right) - 5, Y(my, 0, 1, top, bottom) - 5, X(mx, 0, 36, left, right) + 5, Y(my, 0, 1, top, bottom) + 5, Accent, 2.2f);
            b.Line(X(mx, 0, 36, left, right) - 5, Y(my, 0, 1, top, bottom) + 5, X(mx, 0, 36, left, right) + 5, Y(my, 0, 1, top, bottom) - 5, Accent, 2.2f);
        }
        foreach (var (mx, my) in new[] { (9f, .845f), (18f, .70f), (27f, .61f) })
        {
            b.Line(X(mx, 0, 36, left, right) - 5, Y(my, 0, 1, top, bottom) - 5, X(mx, 0, 36, left, right) + 5, Y(my, 0, 1, top, bottom) + 5, Amber, 2.2f);
            b.Line(X(mx, 0, 36, left, right) - 5, Y(my, 0, 1, top, bottom) + 5, X(mx, 0, 36, left, right) + 5, Y(my, 0, 1, top, bottom) - 5, Amber, 2.2f);
        }

        // Axis captions
        b.Text("总生存率", left, top - 20, 14, Muted);
        b.Text("随访时间（月）", right, bottom + 58, 14, Muted, align: SKTextAlign.Right);

        // Legend
        DrawLegend(b, right - 280, 142, [("试验组 (n=180)", Accent), ("对照组 (n=180)", Amber)]);

        // Risk table
        var tableTop = 604;
        b.Text("Number at risk", 64, tableTop - 6, 15, Ink, bold: true);
        var times = new[] { 0, 6, 12, 18, 24, 30, 36 };
        var tx = times.Select(t => X(t, 0, 36, left, right)).ToArray();
        b.Line(64, tableTop + 10, 1136, tableTop + 10, Grid, 1);
        b.Circle(76, tableTop + 34, 5, Accent);
        b.Text("试验组", 90, tableTop + 39, 14, Ink);
        var txCounts = new[] { 180, 168, 150, 132, 118, 102, 86 };
        for (var i = 0; i < times.Length; i++) b.Text(txCounts[i].ToString(), tx[i], tableTop + 39, 14, Ink, align: SKTextAlign.Center);
        b.Circle(76, tableTop + 64, 5, Amber);
        b.Text("对照组", 90, tableTop + 69, 14, Ink);
        var ctrlCounts = new[] { 180, 160, 138, 112, 92, 74, 58 };
        for (var i = 0; i < times.Length; i++) b.Text(ctrlCounts[i].ToString(), tx[i], tableTop + 69, 14, Ink, align: SKTextAlign.Center);
        b.Footer("SAS 9.4 · PROC LIFETEST · ODS GRAPHICS / SURVIVALPLOT");
    });

    public static byte[] RiskTable() => Run(b =>
    {
        b.Title("各访视点受试者数量与累计事件", "REPORT-301 · 数据截止日期 2026-11-30 · 按治疗组汇总");

        var times = new[] { "基线", "第 6 月", "第 12 月", "第 18 月", "第 24 月", "第 30 月", "第 36 月" };
        var rows = new (string Label, int[] Values, SKColor Color)[]
        {
            ("试验组", [180, 168, 150, 132, 118, 102, 86], Accent),
            ("对照组", [180, 160, 138, 112, 92, 74, 58], Amber),
            ("合计", [360, 328, 288, 244, 210, 176, 144], Teal)
        };

        const float left = 70, right = 1130, headerTop = 172, headerHeight = 54, rowHeight = 72;
        b.Rect(SKRect.Create(left, headerTop, right - left, headerHeight), SKColor.Parse("#F1F0FA"), 12);
        b.Text("组别", left + 22, headerTop + 33, 15, Ink, bold: true);
        for (var i = 0; i < times.Length; i++)
        {
            var cx = left + 250 + i * 122;
            b.Text(times[i], cx, headerTop + 33, 15, Ink, bold: true, align: SKTextAlign.Center);
        }

        for (var r = 0; r < rows.Length; r++)
        {
            var y = headerTop + headerHeight + 14 + r * (rowHeight + 10);
            var fill = r == 2 ? SKColor.Parse("#F0FAF7") : Paper;
            b.Rect(SKRect.Create(left, y, right - left, rowHeight), fill, 14);
            b.StrokeRect(SKRect.Create(left, y, right - left, rowHeight), r == 2 ? SKColor.Parse("#CFEDE6") : Grid, 14);
            b.Rect(SKRect.Create(left + 22, y + 26, 6, 22), rows[r].Color, 3);
            b.Text(rows[r].Label, left + 42, y + 43, 17, Ink, bold: true);
            for (var i = 0; i < times.Length; i++)
            {
                var cx = left + 250 + i * 122;
                b.Text(rows[r].Values[i].ToString(), cx, y + 44, 19, Ink, bold: r == 2, align: SKTextAlign.Center);
            }
        }

        // Summary chips
        var chipY = 590;
        DrawChip(b, 70, chipY, 310, 82, "随机入组", "360 例", Accent);
        DrawChip(b, 400, chipY, 310, 82, "完成 36 个月随访", "144 例", Teal);
        DrawChip(b, 730, chipY, 310, 82, "删失或提前退出", "216 例", Amber);

        b.Text("注：风险集人数为各访视点仍在随访且未发生终点事件的受试者。", 70, 704, 13.5f, Muted);
    });

    public static byte[] CoxForestPlot() => Run(b =>
    {
        b.Title("Cox 比例风险模型森林图", "多变量校正 HR 及 95% CI · N = 360 · 事件数 146");

        var rows = new (string Label, float Hr, float Lo, float Hi, bool Significant)[]
        {
            ("年龄 ≥ 65 岁 vs < 65 岁", 1.24f, 0.96f, 1.60f, false),
            ("男性 vs 女性", 1.18f, 0.92f, 1.51f, false),
            ("ECOG 1 vs 0", 1.42f, 1.08f, 1.87f, true),
            ("ECOG ≥ 2 vs 0", 1.96f, 1.38f, 2.78f, true),
            ("III / IV 期 vs I / II 期", 1.73f, 1.26f, 2.37f, true),
            ("试验组 vs 对照组", 0.68f, 0.53f, 0.87f, true)
        };

        const float plotLeft = 468, plotRight = 918, top = 188, rowGap = 72;
        const float min = 0.45f, max = 3.2f;
        var bottom = top + rows.Length * rowGap - 16;

        // Grid and ticks on a log scale
        var ticks = new[] { 0.5f, 0.75f, 1f, 1.5f, 2f, 3f };
        foreach (var tick in ticks)
        {
            var x = LogX(tick, min, max, plotLeft, plotRight);
            b.Line(x, top - 20, x, bottom, tick == 1f ? SKColor.Parse("#9CA3AF") : Grid, tick == 1f ? 1.6f : 1f, dashed: tick == 1f);
            b.Text(tick.ToString("0.##"), x, bottom + 28, 14, tick == 1f ? Ink : Muted, align: SKTextAlign.Center);
        }
        b.Text("HR 越低越好", plotLeft - 12, top - 28, 13.5f, Muted);
        b.Text("HR 越高风险越大", plotRight, top - 28, 13.5f, Muted, align: SKTextAlign.Right);
        b.Text("HR (95% CI)", 962, top - 28, 14, Ink, bold: true);

        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var cy = top + i * rowGap + 8;
            b.Text(row.Label, 70, cy + 5, 16, Ink);
            var xLo = LogX(row.Lo, min, max, plotLeft, plotRight);
            var xHi = LogX(row.Hi, min, max, plotLeft, plotRight);
            var xHr = LogX(row.Hr, min, max, plotLeft, plotRight);
            var color = row.Significant ? Accent : SKColor.Parse("#7C8AA5");
            b.Line(xLo, cy, xHi, cy, color, 2.6f);
            b.Line(xLo, cy - 7, xLo, cy + 7, color, 2.2f);
            b.Line(xHi, cy - 7, xHi, cy + 7, color, 2.2f);
            var half = Math.Clamp(6.5f + (float)Math.Log(row.Hi / row.Lo) * 4.5f, 6.5f, 13f);
            b.Rect(SKRect.Create(xHr - half, cy - half, half * 2, half * 2), color, 3);
            b.Text($"{row.Hr:0.00} ({row.Lo:0.00}–{row.Hi:0.00})", 962, cy + 5, 15.5f, row.Significant ? Ink : Muted, bold: row.Significant);
        }

        // Footer notes
        b.Line(70, 648, 1130, 648, Grid, 1);
        b.Text("校正因素：年龄、性别、ECOG 评分、疾病分期、治疗组", 70, 678, 14, Muted);
        b.Text("Harrell's C = 0.71 · 全局 Wald χ² = 28.6 (df = 6, p < 0.001)", 70, 704, 14, Muted);
        DrawLegend(b, 858, 668, [("差异有统计学意义", Accent), ("差异无统计学意义", SKColor.Parse("#7C8AA5"))]);
    });

    public static byte[] CoxDiagnostics() => Run(b =>
    {
        b.Title("比例风险假设检验（Schoenfeld 残差）", "各协变量全局检验 p 值 · 虚线为检验水准 α = 0.05");

        var rows = new (string Label, float P)[]
        {
            ("年龄 ≥ 65 岁", 0.42f),
            ("男性", 0.31f),
            ("ECOG 评分", 0.08f),
            ("疾病分期", 0.046f),
            ("治疗组", 0.62f)
        };

        const float left = 250, right = 1020, top = 210, rowGap = 80, min = 0, max = 0.8f;
        for (var t = 0; t <= 8; t++)
        {
            var x = X(t * 0.1f, min, max, left, right);
            b.Line(x, top - 24, x, top + rows.Length * rowGap - 18, Grid, 1);
            b.Text((t * 0.1f).ToString("0.0"), x, top + rows.Length * rowGap + 6, 13.5f, Muted, align: SKTextAlign.Center);
        }

        var thresholdX = X(0.05f, min, max, left, right);
        b.Line(thresholdX, top - 36, thresholdX, top + rows.Length * rowGap - 18, Red, 1.8f, dashed: true);
        b.Text("α = 0.05", thresholdX + 8, top - 22, 13, Red, bold: true);

        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var cy = top + i * rowGap;
            var color = row.P < 0.05f ? Red : Teal;
            b.Text(row.Label, 70, cy + 6, 16, Ink);
            b.Rect(SKRect.Create(left, cy - 12, right - left, 24), SKColor.Parse("#F2F3F7"), 12);
            var width = Math.Max(18, X(row.P, min, max, left, right) - left);
            b.Rect(SKRect.Create(left, cy - 12, width, 24), color, 12);
            b.Text($"p = {row.P:0.000}", Math.Min(left + width + 12, right - 90), cy + 5, 14.5f, Ink, bold: row.P < 0.05f);
        }

        b.Rect(SKRect.Create(70, 640, 1060, 62), SKColor.Parse("#FEF3F2"), 14);
        b.Rect(SKRect.Create(70, 640, 6, 62), Red, 3);
        b.Text("解读：疾病分期的 p = 0.046 < 0.05，提示存在非比例风险；建议按分期分层后再报告治疗效应。", 92, 677, 14.5f, SKColor.Parse("#8A2F2C"));
    });

    public static byte[] AeOverview() => Run(b =>
    {
        b.Title("不良事件发生率（按系统器官分类）", "安全性分析集 · 试验组 vs 对照组 · 发生率 ≥ 10%");

        var rows = new (string Label, float Treatment, float Control)[]
        {
            ("血液及淋巴系统", 42.3f, 38.1f),
            ("胃肠系统", 36.7f, 29.4f),
            ("全身性反应", 31.2f, 27.8f),
            ("皮肤及皮下组织", 24.5f, 18.9f),
            ("神经系统", 19.8f, 16.2f),
            ("代谢及营养", 14.3f, 11.7f)
        };

        const float left = 250, right = 1090, top = 206, rowGap = 74, min = 0, max = 50;
        for (var t = 0; t <= 5; t++)
        {
            var x = X(t * 10, min, max, left, right);
            b.Line(x, top - 28, x, top + rows.Length * rowGap - 20, Grid, 1);
            b.Text($"{t * 10}%", x, top + rows.Length * rowGap + 4, 13.5f, Muted, align: SKTextAlign.Center);
        }
        DrawLegend(b, 830, 142, [("试验组", Accent), ("对照组", Amber)]);

        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var cy = top + i * rowGap;
            b.Text(row.Label, 70, cy + 8, 16, Ink);
            var wT = X(row.Treatment, min, max, left, right) - left;
            var wC = X(row.Control, min, max, left, right) - left;
            b.Rect(SKRect.Create(left, cy - 17, wT, 15), Accent, 7.5f);
            b.Rect(SKRect.Create(left, cy + 3, wC, 15), Amber, 7.5f);
            b.Text($"{row.Treatment:0.0}%", left + wT + 8, cy - 3, 13.5f, Accent, bold: true);
            b.Text($"{row.Control:0.0}%", left + wC + 8, cy + 17, 13.5f, SKColor.Parse("#B87A1E"), bold: true);
        }

        b.Text("注：按 MedDRA 26.1 系统器官分类（SOC）汇总，同一受试者可能报告多个 SOC。", 70, 704, 13.5f, Muted);
    });

    public static byte[] AeSeverity() => Run(b =>
    {
        b.Title("常见不良事件严重程度分布", "按 CTCAE 5.0 分级 · 试验组 · 发生率 ≥ 5%");

        var rows = new (string Label, float G12, float G3, float G4)[]
        {
            ("中性粒细胞减少", 18, 12, 4),
            ("恶心", 22, 4, 0),
            ("疲乏", 20, 3, 0),
            ("贫血", 16, 6, 1),
            ("腹泻", 14, 3, 0),
            ("皮疹", 13, 2, 0)
        };

        const float left = 250, right = 1080, top = 212, rowGap = 74, min = 0, max = 40;
        for (var t = 0; t <= 4; t++)
        {
            var x = X(t * 10, min, max, left, right);
            b.Line(x, top - 30, x, top + rows.Length * rowGap - 20, Grid, 1);
            b.Text($"{t * 10}%", x, top + rows.Length * rowGap + 4, 13.5f, Muted, align: SKTextAlign.Center);
        }
        DrawLegend(b, 690, 142, [("1–2 级", Teal), ("3 级", Amber), ("4 级", Red)]);

        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var cy = top + i * rowGap;
            b.Text(row.Label, 70, cy + 6, 16, Ink);
            var x = left;
            foreach (var (value, color) in new[] { (row.G12, Teal), (row.G3, Amber), (row.G4, Red) })
            {
                if (value <= 0) continue;
                var width = X(value, min, max, left, right) - left;
                b.Rect(SKRect.Create(x, cy - 14, width, 28), color, 7);
                if (width > 26) b.Text($"{value:0}", x + width / 2, cy + 5, 13.5f, Paper, bold: true, align: SKTextAlign.Center);
                x += width + 2;
            }
            b.Text($"{row.G12 + row.G3 + row.G4:0} 例", x + 10, cy + 5, 13.5f, Muted);
        }

        b.Rect(SKRect.Create(70, 640, 1060, 58), SKColor.Parse("#F0FAF7"), 14);
        b.Rect(SKRect.Create(70, 640, 6, 58), Teal, 3);
        b.Text("3 级及以上不良事件总体发生率 21.7%，经剂量调整后均好转或痊愈，未发生治疗相关死亡。", 92, 675, 14.5f, SKColor.Parse("#1F5D52"));
    });

    public static byte[] MmrmLsMeans() => Run(b =>
    {
        b.Title("MMRM 模型 LS 均值及 95% CI", "主要终点较基线变化值 · 重复测量混合效应模型 · 意向治疗人群");

        const float left = 112, right = 1120, top = 180, bottom = 594;
        const float minY = -0.2f, maxY = 1.6f;
        DrawAxes(b, left, right, top, bottom, 0, 4, minY, maxY, 1, 0.2f, v => v == 0 ? "基线" : $"第 {v * 4} 周", v => $"{v:0.0}");

        var visits = new[] { 0f, 1f, 2f, 3f, 4f };
        var treatment = new (float V, float M, float Lo, float Hi)[] { (0, 0f, 0f, 0f), (1, .42f, .32f, .52f), (2, .78f, .66f, .90f), (3, 1.02f, .88f, 1.16f), (4, 1.18f, 1.02f, 1.34f) };
        var control = new (float V, float M, float Lo, float Hi)[] { (0, 0f, 0f, 0f), (1, .21f, .11f, .31f), (2, .44f, .32f, .56f), (3, .58f, .44f, .72f), (4, .66f, .51f, .81f) };
        DrawErrorSeries(b, treatment, left, right, top, bottom, 0, 4, minY, maxY, Accent, "试验组 + 标准治疗");
        DrawErrorSeries(b, control, left, right, top, bottom, 0, 4, minY, maxY, Amber, "安慰剂 + 标准治疗");
        DrawLegend(b, 830, 142, [("试验组 + 标准治疗", Accent), ("安慰剂 + 标准治疗", Amber)]);

        b.Text("较基线变化值（LS Mean）", left, top - 20, 14, Muted);

        // Difference annotation
        var x4 = X(4, 0, 4, left, right);
        b.Line(x4, Y(1.34f, minY, maxY, top, bottom) - 16, x4, Y(1.34f, minY, maxY, top, bottom) - 60, Grid, 1);
        b.Rect(SKRect.Create(760, 630, 370, 62), SKColor.Parse("#F1F0FA"), 14);
        b.Text("第 16 周组间差异  0.52 (95% CI 0.31–0.73)", 782, 656, 14.5f, Ink, bold: true);
        b.Text("p < 0.001 · 校正基线、访视、治疗与交互项", 782, 678, 13, Muted);
    });

    public static byte[] LabBoxplot() => Run(b =>
    {
        b.Title("ALT 按访视的分布（U/L）", "安全性实验室数据 · 箱线图 · 绿色阴影为正常参考范围 7–40 U/L");

        const float left = 112, right = 1110, top = 182, bottom = 596;
        DrawAxes(b, left, right, top, bottom, 0, 3, 0, 100, 1, 20, v => v switch { 0 => "基线", 1 => "第 4 周", 2 => "第 8 周", 3 => "第 12 周", _ => "" }, v => $"{v:0}");

        // Reference band
        var bandTop = Y(40, 0, 100, top, bottom);
        var bandBottom = Y(7, 0, 100, top, bottom);
        b.Rect(SKRect.Create(left, bandTop, right - left, bandBottom - bandTop), SKColor.Parse("#EAF7F1"));
        b.Line(left, bandTop, right, bandTop, SKColor.Parse("#9AD6BF"), 1.2f, dashed: true);
        b.Text("ULN 40", left + 10, bandTop - 8, 13, SKColor.Parse("#2B8A6E"), bold: true);
        b.Text("LLN 7", left + 10, bandBottom - 8, 13, SKColor.Parse("#2B8A6E"), bold: true);

        var boxes = new (float Min, float Q1, float Median, float Q3, float Max)[]
        {
            (9, 18, 25, 34, 58),
            (10, 19, 27, 37, 66),
            (10, 18, 26, 35, 61),
            (11, 20, 28, 38, 70)
        };

        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            var cx = left + 100 + i * ((right - left - 200) / 3f);
            const float halfWidth = 62;
            var color = Accent;
            b.Line(cx, Y(box.Max, 0, 100, top, bottom), cx, Y(box.Q3, 0, 100, top, bottom), color, 2);
            b.Line(cx, Y(box.Q1, 0, 100, top, bottom), cx, Y(box.Min, 0, 100, top, bottom), color, 2);
            b.Line(cx - 18, Y(box.Max, 0, 100, top, bottom), cx + 18, Y(box.Max, 0, 100, top, bottom), color, 2);
            b.Line(cx - 18, Y(box.Min, 0, 100, top, bottom), cx + 18, Y(box.Min, 0, 100, top, bottom), color, 2);
            var q3 = Y(box.Q3, 0, 100, top, bottom);
            var q1 = Y(box.Q1, 0, 100, top, bottom);
            b.Rect(SKRect.Create(cx - halfWidth, q3, halfWidth * 2, q1 - q3), SKColor.Parse("#EDEAFB"), 8);
            b.StrokeRect(SKRect.Create(cx - halfWidth, q3, halfWidth * 2, q1 - q3), color, 8);
            b.Line(cx - halfWidth, Y(box.Median, 0, 100, top, bottom), cx + halfWidth, Y(box.Median, 0, 100, top, bottom), color, 3.2f);
            b.Circle(cx + halfWidth + 30, Y(box.Max + 7, 0, 100, top, bottom), 4, SKColor.Parse("#C9CEDA"));
            b.Text($"n = 360", cx, bottom + 40, 13, Muted, align: SKTextAlign.Center);
        }

        b.Text("ALT（U/L）", left, top - 20, 14, Muted);
        b.Text("箱体为四分位距，中线为中位数，须线延伸至 1.5 × IQR；灰点为超出范围的值。", 70, 704, 13.5f, Muted);
    });

    public static byte[] LabHistogram() => Run(b =>
    {
        b.Title("基线 ALT 分布与参考上限", "直方图 · 安全性分析集 n = 360 · 参考上限 40 U/L");

        var bins = new (string Label, float Count)[] { ("0–10", 14), ("10–20", 62), ("20–30", 96), ("30–40", 78), ("40–50", 52), ("50–60", 30), ("60–70", 16), ("70–80", 8), ("80–90", 4) };
        const float left = 112, right = 1110, top = 184, bottom = 600, maxCount = 100;

        for (var t = 0; t <= 5; t++)
        {
            var y = Y(t * 20, 0, maxCount, top, bottom);
            b.Line(left, y, right, y, Grid, 1);
            b.Text($"{t * 20}", left - 14, y + 5, 13.5f, Muted, align: SKTextAlign.Right);
        }

        var slot = (right - left) / bins.Length;
        var barWidth = slot - 16;
        for (var i = 0; i < bins.Length; i++)
        {
            var x = left + i * slot + 8;
            var h = (bins[i].Count / maxCount) * (bottom - top);
            var color = i >= 4 ? SKColor.Parse("#E8A23A") : Accent;
            b.Rect(SKRect.Create(x, bottom - h, barWidth, h), color, 8);
            b.Text($"{bins[i].Count:0}", x + barWidth / 2, bottom - h - 9, 13.5f, Ink, bold: true, align: SKTextAlign.Center);
            b.Text(bins[i].Label, x + barWidth / 2, bottom + 26, 13.5f, Muted, align: SKTextAlign.Center);
        }

        var ulnX = left + 4 * slot;
        b.Line(ulnX, top - 18, ulnX, bottom + 4, Red, 2, dashed: true);
        b.Rect(SKRect.Create(ulnX - 66, top - 48, 132, 28), SKColor.Parse("#FEE9E7"), 14);
        b.Text("ULN = 40 U/L", ulnX, top - 29, 13.5f, SKColor.Parse("#A33A35"), bold: true, align: SKTextAlign.Center);

        b.Text("受试者数", left, top - 22, 14, Muted);
        b.Text("基线 ALT 区间（U/L）", right, bottom + 60, 14, Muted, align: SKTextAlign.Right);
        b.Text("共 24 例（6.7%）基线 ALT 高于参考上限，其中 3 例 ≥ 3 × ULN。", 70, 704, 13.5f, Muted);
    });

    public static byte[] TumorWaterfall() => Run(b =>
    {
        b.Title("靶病灶最佳变化率瀑布图", "RECIST 1.1 · 可评估受试者 n = 36 · 按变化幅度由高到低排序");

        var changes = new float[] { 46, 38, 31, 24, 19, 15, 12, 9, 6, 4, 2, 0, -3, -6, -9, -12, -15, -19, -23, -27, -31, -36, -41, -47, -53, -60, -68, -76, -84, -100, -100, -100, -100, -100, -100, -100 };
        const float left = 112, right = 1132, top = 180, bottom = 590, minY = -100, maxY = 60;
        DrawAxes(b, left, right, top, bottom, 0, changes.Length, minY, maxY, 1, 20, null, v => $"{v:0}%", showXLabels: false);

        var zeroY = Y(0, minY, maxY, top, bottom);
        var slot = (right - left) / changes.Length;
        for (var i = 0; i < changes.Length; i++)
        {
            var value = changes[i];
            var color = value >= 20 ? Red : value <= -30 ? Teal : SKColor.Parse("#9AA6BD");
            var x = left + i * slot + 3;
            var yValue = Y(value, minY, maxY, top, bottom);
            var yTop = Math.Min(yValue, zeroY);
            var height = Math.Max(2, Math.Abs(yValue - zeroY));
            b.Rect(SKRect.Create(x, yTop, slot - 6, height), color, 4);
        }

        // Threshold lines
        var pdY = Y(20, minY, maxY, top, bottom);
        var prY = Y(-30, minY, maxY, top, bottom);
        b.Line(left, pdY, right, pdY, SKColor.Parse("#B94A46"), 1.6f, dashed: true);
        b.Text("PD 阈值 +20%", right, pdY - 8, 13.5f, SKColor.Parse("#B94A46"), bold: true, align: SKTextAlign.Right);
        b.Line(left, prY, right, prY, SKColor.Parse("#0B7F70"), 1.6f, dashed: true);
        b.Text("PR 阈值 −30%", left + 10, prY - 8, 13.5f, SKColor.Parse("#0B7F70"), bold: true);

        // Baseline and axis captions
        b.Line(left, zeroY, right, zeroY, SKColor.Parse("#9CA3AF"), 1.4f);
        b.Text("最佳变化率（%）", left, top - 20, 14, Muted);
        b.Text("受试者（每根柱代表 1 例）", right, bottom + 36, 14, Muted, align: SKTextAlign.Right);
        DrawLegend(b, 730, 142, [("PD（≥ +20%）", Red), ("SD", SKColor.Parse("#9AA6BD")), ("PR / CR（≤ −30%）", Teal)]);

        b.Rect(SKRect.Create(70, 654, 1060, 56), SKColor.Parse("#F1F0FA"), 14);
        b.Text("最佳总体缓解：CR 4 例，PR 18 例，SD 8 例，PD 6 例；确认的客观缓解率（ORR）为 61.1%。", 92, 688, 14.5f, Ink);
    });

    public static byte[] TumorOrr() => Run(b =>
    {
        b.Title("最佳总体缓解（BOR）构成", "试验组 vs 对照组 · 可评估人群 · RECIST 1.1");

        var arms = new (string Label, int Cr, int Pr, int Sd, int Pd)[]
        {
            ("试验组\n(n = 36)", 4, 18, 8, 6),
            ("对照组\n(n = 36)", 1, 9, 17, 9)
        };
        var colors = new[] { SKColor.Parse("#0B7F70"), SKColor.Parse("#37B49E"), SKColor.Parse("#E8A23A"), SKColor.Parse("#D9534F") };
        var names = new[] { "CR", "PR", "SD", "PD" };
        const float left = 230, right = 1100, top = 236, rowGap = 132, max = 36;

        DrawLegend(b, 720, 142, [("CR 完全缓解", colors[0]), ("PR 部分缓解", colors[1]), ("SD 疾病稳定", colors[2]), ("PD 疾病进展", colors[3])]);

        for (var r = 0; r < arms.Length; r++)
        {
            var arm = arms[r];
            var cy = top + r * rowGap;
            var labelLines = arm.Label.Split('\n');
            b.Text(labelLines[0], 70, cy - 2, 17, Ink, bold: true);
            b.Text(labelLines[1], 70, cy + 22, 14, Muted);

            var values = new[] { arm.Cr, arm.Pr, arm.Sd, arm.Pd };
            var x = left;
            for (var i = 0; i < values.Length; i++)
            {
                var width = values[i] / (float)max * (right - left);
                b.Rect(SKRect.Create(x, cy - 24, Math.Max(2, width - 3), 48), colors[i], 8);
                if (width > 42)
                {
                    b.Text($"{values[i]}", x + width / 2, cy + 1, 15, Paper, bold: true, align: SKTextAlign.Center);
                    b.Text($"{values[i] / 36f * 100:0.0}%", x + width / 2, cy + 20, 12.5f, Paper, align: SKTextAlign.Center);
                }
                x += width;
            }
        }

        // Axis
        for (var t = 0; t <= 6; t++)
        {
            var x = left + t * 6 / 36f * (right - left);
            b.Line(x, 580, x, 588, SKColor.Parse("#9CA3AF"), 1.2f);
            b.Text($"{t * 6}", x, 610, 13.5f, Muted, align: SKTextAlign.Center);
        }
        b.Text("受试者数（例）", right, 634, 13.5f, Muted, align: SKTextAlign.Right);

        DrawChip(b, 70, 660, 330, 56, "试验组 ORR", "61.1% (22/36)", Teal);
        DrawChip(b, 420, 660, 330, 56, "对照组 ORR", "27.8% (10/36)", Amber);
        DrawChip(b, 770, 660, 330, 56, "组间差异", "33.3% · p = 0.004", Accent);
    });

    private static byte[] Run(Action<Board> draw)
    {
        using var board = new Board();
        draw(board);
        return board.ToPng();
    }

    private static void DrawAxes(
        Board b, float left, float right, float top, float bottom,
        float minX, float maxX, float minY, float maxY, float xStep, float yStep,
        Func<float, string>? xFormat = null, Func<float, string>? yFormat = null, bool showXLabels = true)
    {
        for (var v = minY; v <= maxY + 0.0001f; v += yStep)
        {
            var y = Y(v, minY, maxY, top, bottom);
            b.Line(left, y, right, y, Grid, 1);
            if (yFormat is not null)
            {
                b.Text(yFormat(v), left - 14, y + 5, 13.5f, Muted, align: SKTextAlign.Right);
            }
        }

        var count = (int)Math.Round((maxX - minX) / xStep);
        for (var i = 0; i <= count; i++)
        {
            var value = minX + i * xStep;
            var x = X(value, minX, maxX, left, right);
            b.Line(x, top, x, bottom, SKColor.Parse("#F0F1F5"), 1);
            if (showXLabels && xFormat is not null)
            {
                b.Text(xFormat(value), x, bottom + 28, 13.5f, Muted, align: SKTextAlign.Center);
            }
        }
        b.Line(left, top, left, bottom, SKColor.Parse("#C9CEDA"), 1.2f);
        b.Line(left, bottom, right, bottom, SKColor.Parse("#C9CEDA"), 1.2f);
    }

    private static void DrawStepCurve(Board b, (float X, float Y)[] points, float left, float right, float top, float bottom, float minX, float maxX, float minY, float maxY, SKColor color, float width)
    {
        using var path = new SKPath();
        path.MoveTo(X(points[0].X, minX, maxX, left, right), Y(points[0].Y, minY, maxY, top, bottom));
        for (var i = 1; i < points.Length; i++)
        {
            var px = X(points[i].X, minX, maxX, left, right);
            var prevY = Y(points[i - 1].Y, minY, maxY, top, bottom);
            var py = Y(points[i].Y, minY, maxY, top, bottom);
            path.LineTo(px, prevY);
            path.LineTo(px, py);
        }
        using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeJoin = SKStrokeJoin.Round };
        b.Canvas.DrawPath(path, paint);
    }

    private static void DrawErrorSeries(Board b, (float V, float M, float Lo, float Hi)[] points, float left, float right, float top, float bottom, float minX, float maxX, float minY, float maxY, SKColor color, string _)
    {
        using var path = new SKPath();
        for (var i = 0; i < points.Length; i++)
        {
            var px = X(points[i].V, minX, maxX, left, right);
            var py = Y(points[i].M, minY, maxY, top, bottom);
            if (i == 0) path.MoveTo(px, py); else path.LineTo(px, py);
        }
        using var stroke = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.2f, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
        b.Canvas.DrawPath(path, stroke);

        foreach (var p in points)
        {
            var px = X(p.V, minX, maxX, left, right);
            var py = Y(p.M, minY, maxY, top, bottom);
            if (p.Hi > p.Lo)
            {
                var hi = Y(p.Hi, minY, maxY, top, bottom);
                var lo = Y(p.Lo, minY, maxY, top, bottom);
                b.Line(px, hi, px, lo, color, 2.2f);
                b.Line(px - 8, hi, px + 8, hi, color, 2.2f);
                b.Line(px - 8, lo, px + 8, lo, color, 2.2f);
            }
            b.Circle(px, py, 7.5f, Paper);
            b.Circle(px, py, 5.5f, color);
        }
    }

    private static void DrawLegend(Board b, float x, float y, IReadOnlyList<(string Label, SKColor Color)> items)
    {
        var cursor = x;
        foreach (var (label, color) in items)
        {
            b.Rect(SKRect.Create(cursor, y - 9, 12, 12), color, 3);
            b.Text(label, cursor + 19, y + 1, 13.5f, Muted);
            cursor += 30 + b.TextWidth(label, 13.5f);
        }
    }

    private static void DrawChip(Board b, float x, float y, float width, float height, string label, string value, SKColor color)
    {
        b.Rect(SKRect.Create(x, y, width, height), SKColor.Parse("#FAFAFD"), 14);
        b.StrokeRect(SKRect.Create(x, y, width, height), Grid, 14);
        b.Rect(SKRect.Create(x + 18, y + height / 2 - 15, 5, 30), color, 2.5f);
        b.Text(label, x + 36, y + height / 2 - 2, 13.5f, Muted);
        b.Text(value, x + 36, y + height / 2 + 20, 18, Ink, bold: true);
    }

    private static float X(float value, float min, float max, float left, float right) =>
        left + (value - min) / (max - min) * (right - left);

    private static float Y(float value, float min, float max, float top, float bottom) =>
        bottom - (value - min) / (max - min) * (bottom - top);

    private static float LogX(float value, float min, float max, float left, float right) =>
        left + (MathF.Log(value) - MathF.Log(min)) / (MathF.Log(max) - MathF.Log(min)) * (right - left);

    private sealed class Board : IDisposable
    {
        private readonly SKBitmap _bitmap;
        private readonly SKTypeface _regular;
        private readonly SKTypeface _bold;
        private readonly Dictionary<(string Text, float Size, bool Bold), SKFont> _fonts = [];

        public Board()
        {
            _bitmap = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            Canvas = new SKCanvas(_bitmap);
            _regular = SKTypeface.FromFamilyName("Microsoft YaHei UI", SKFontStyle.Normal)
                       ?? SKTypeface.FromFamilyName("Microsoft YaHei", SKFontStyle.Normal)
                       ?? SKTypeface.Default;
            _bold = SKTypeface.FromFamilyName("Microsoft YaHei UI", SKFontStyle.Bold)
                    ?? SKTypeface.FromFamilyName("Microsoft YaHei", SKFontStyle.Bold)
                    ?? _regular;
            Canvas.Clear(Page);
            Fill(SKRect.Create(20, 20, Width - 40, Height - 40), Paper, 26);
            Stroke(SKRect.Create(20, 20, Width - 40, Height - 40), Border, 26);
        }

        public SKCanvas Canvas { get; }

        public void Title(string title, string subtitle)
        {
            Fill(SKRect.Create(64, 54, 6, 42), Accent, 3);
            Text(title, 86, 86, 32, Ink, bold: true);
            Text(subtitle, 86, 118, 16, Muted);
        }

        public void Footer(string text)
        {
            Text(text, 64, 716, 12.5f, Muted);
            Text("SAS Code Hub · ODS OUTPUT", 1136, 716, 12.5f, SKColor.Parse("#9CA3AF"), align: SKTextAlign.Right);
        }

        public void Text(string text, float x, float y, float size, SKColor color, bool bold = false, SKTextAlign align = SKTextAlign.Left)
        {
            using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
            var font = Font(text, size, bold);
            Canvas.DrawText(text, x, y, align, font, paint);
        }

        public float TextWidth(string text, float size, bool bold = false) => Font(text, size, bold).MeasureText(text);

        public void Line(float x1, float y1, float x2, float y2, SKColor color, float width = 1f, bool dashed = false)
        {
            using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round };
            if (!dashed)
            {
                Canvas.DrawLine(x1, y1, x2, y2, paint);
                return;
            }
            var dx = x2 - x1;
            var dy = y2 - y1;
            var length = MathF.Sqrt(dx * dx + dy * dy);
            if (length <= 0) return;
            const float dash = 8f, gap = 6f;
            for (float d = 0; d < length; d += dash + gap)
            {
                var end = Math.Min(d + dash, length);
                Canvas.DrawLine(x1 + dx * d / length, y1 + dy * d / length, x1 + dx * end / length, y1 + dy * end / length, paint);
            }
        }

        public void Rect(SKRect rect, SKColor fill, float radius = 0)
        {
            using var paint = new SKPaint { Color = fill, IsAntialias = true, Style = SKPaintStyle.Fill };
            if (radius > 0) Canvas.DrawRoundRect(rect, radius, radius, paint); else Canvas.DrawRect(rect, paint);
        }

        public void StrokeRect(SKRect rect, SKColor stroke, float radius = 0, float width = 1f)
        {
            using var paint = new SKPaint { Color = stroke, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width };
            if (radius > 0) Canvas.DrawRoundRect(rect, radius, radius, paint); else Canvas.DrawRect(rect, paint);
        }

        public void Circle(float cx, float cy, float radius, SKColor fill)
        {
            using var paint = new SKPaint { Color = fill, IsAntialias = true, Style = SKPaintStyle.Fill };
            Canvas.DrawCircle(cx, cy, radius, paint);
        }

        private void Fill(SKRect rect, SKColor color, float radius) => Rect(rect, color, radius);

        private void Stroke(SKRect rect, SKColor color, float radius) => StrokeRect(rect, color, radius);

        private SKFont Font(string text, float size, bool bold)
        {
            var key = (text, size, bold);
            if (_fonts.TryGetValue(key, out var cached))
            {
                return cached;
            }
            var font = new SKFont(bold ? _bold : _regular, size)
            {
                Edging = SKFontEdging.Antialias,
                Subpixel = true
            };
            _fonts[key] = font;
            return font;
        }

        public byte[] ToPng()
        {
            using var image = SKImage.FromBitmap(_bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        public void Dispose()
        {
            foreach (var font in _fonts.Values) font.Dispose();
            Canvas.Dispose();
            _bitmap.Dispose();
            if (!ReferenceEquals(_bold, _regular) && !ReferenceEquals(_bold, SKTypeface.Default))
            {
                _bold.Dispose();
            }
            if (!ReferenceEquals(_regular, SKTypeface.Default))
            {
                _regular.Dispose();
            }
        }
    }
}
