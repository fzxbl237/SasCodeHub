using SasCodeHub.Models;

namespace SasCodeHub.Services;

/// <summary>The six demo posts a fresh install starts with: real-looking SAS programs plus generated output charts.</summary>
public static class SampleData
{
    public static IReadOnlyList<PostDraft> BuildDrafts()
    {
        var now = DateTime.Now;
        return
        [
            new PostDraft
            {
                Title = "Kaplan-Meier 生存曲线与风险表",
                Summary = "使用 PROC LIFETEST 估计总生存期，输出试验组与对照组的生存曲线、中位生存时间及风险集人数。",
                Author = "林知远",
                Category = "生存分析",
                Tags = ["生存分析", "Kaplan-Meier", "PROC LIFETEST", "风险表"],
                FileName = "km_survival_curves.sas",
                CreatedAt = now.AddDays(-9).AddHours(-3),
                UpdatedAt = now.AddHours(-5),
                SeedViews = 148,
                SeedFavorite = true,
                Notes = "先用 PROC FORMAT 定义治疗组标签，再通过 ODS GRAPHICS 的 SURVIVALPLOT 输出曲线，ATRISK 选项生成风险表。若需组间比较，在 PROC LIFETEST 中加入 STRATA 语句即可得到 Log-rank 检验。",
                Code = """
                    /*=============================================================
                      项目：REPORT-301 总生存期分析
                      方法：Kaplan-Meier 乘积限估计 + 风险集人数
                      数据：ADTTE（分析数据集），时间单位：月
                    =============================================================*/
                    proc format;
                        value trtfmt 1 = '试验组'
                                     2 = '对照组';
                    run;

                    ods graphics on / reset=all imagename="km_curves"
                                       width=12cm height=8cm;
                    ods output ProductLimitEstimates = work.km_estimates
                               CensoredSummary      = work.km_summary;

                    title1 "Kaplan-Meier 总生存期曲线";
                    title2 "REPORT-301 · 试验组 vs 对照组";

                    proc lifetest data=adtte
                                  plots=(survival(atrisk=0 to 36 by 6))
                                  timelist=0 6 12 18 24 30 36
                                  outsurv=work.km_surv;
                        time aval * cnsr(1);
                        strata trt / test=logrank;
                        format trt trtfmt.;
                    run;

                    /* 中位生存时间与 95% CI */
                    proc print data=work.km_summary noobs label;
                        var Stratum Median LowerMedian UpperMedian;
                        label Stratum     = "治疗组"
                              Median      = "中位 OS（月）"
                              LowerMedian = "95% CI 下限"
                              UpperMedian = "95% CI 上限";
                    run;

                    /* 各访视点风险集人数 */
                    title1 "各访视点受试者数量与累计事件";
                    proc freq data=adtte noprint;
                        tables trt * visit / out=work.atrisk;
                    run;
                    """,
                Images =
                [
                    new ImageDraft { FileName = "km_curves.png", Caption = "试验组与对照组的总生存期曲线（含删失标记）", Data = SampleImageFactory.KaplanMeierCurves() },
                    new ImageDraft { FileName = "km_risk_table.png", Caption = "各访视点风险集人数与随访完成情况", Data = SampleImageFactory.RiskTable() }
                ]
            },
            new PostDraft
            {
                Title = "Cox 比例风险回归与森林图",
                Summary = "用 PROC PHREG 拟合多变量 Cox 模型，检查比例风险假设，并将 HR 与 95% CI 绘制成森林图。",
                Author = "周明澈",
                Category = "回归建模",
                Tags = ["Cox回归", "PROC PHREG", "森林图", "比例风险"],
                FileName = "cox_forest_plot.sas",
                CreatedAt = now.AddDays(-7).AddHours(-6),
                UpdatedAt = now.AddDays(-1).AddHours(-2),
                SeedViews = 126,
                SeedFavorite = true,
                Notes = "PHREG 的 CLASS 语句使用 PARAM=EFFECT 编码，参考水平由 REF 指定。ODS OUTPUT ParameterEstimates 获取 HR 与置信区间后，用 PROC SGPLOT 的 HIGHLOW 与 SCATTER 叠加绘制森林图。比例风险假设通过 ASSESS PH 与 Schoenfeld 残差检验判断。",
                Code = """
                    /*=============================================================
                      项目：REPORT-301 多变量 Cox 比例风险模型
                      输出：校正 HR、95% CI、森林图与 PH 假设检验
                    =============================================================*/
                    ods output ParameterEstimates = work.cox_est
                               FitStatistics      = work.cox_fit
                               ConvergenceStatus   = work.cox_conv;

                    proc phreg data=adtte;
                        class trt(ref='2') ecog(ref='0') stage(ref='1') sex(ref='F') / param=effect;
                        model aval * cnsr(1) = age65 sex ecog stage trt / rl;
                        hazardratio '多变量校正模型' age65 sex ecog stage trt / cl=wald;
                        assess ph / resample seed=20261130;
                    run;

                    /* 整理森林图数据：数值化 HR 与置信区间 */
                    data work.forest;
                        set work.cox_est;
                        length label $40;
                        hr    = exp(estimate);
                        lower = exp(estimate - 1.96 * stderr);
                        upper = exp(estimate + 1.96 * stderr);
                        if upcase(parameter) = 'TRT' then label = '试验组 vs 对照组';
                        else label = strip(variable);
                    keep label hr lower upper probchisq;
                    run;

                    ods graphics on / reset=all imagename="cox_forest"
                                       width=13cm height=9cm;
                    title1 "Cox 比例风险模型森林图";
                    title2 "多变量校正 HR 及 95% CI · N = 360";

                    proc sgplot data=work.forest noautolegend;
                        yaxis label="协变量" discreteorder=data reverse;
                        xaxis label="风险比（HR，对数刻度）" type=log min=0.4 max=3.2;
                        highlow y=label low=lower high=upper / group=label;
                        scatter y=label x=hr / markerattrs=(size=10pt);
                        refline 1 / axis=x lineattrs=(pattern=shortdash color=gray);
                    run;
                    """,
                Images =
                [
                    new ImageDraft { FileName = "cox_forest.png", Caption = "多变量校正 Cox 模型森林图", Data = SampleImageFactory.CoxForestPlot() },
                    new ImageDraft { FileName = "cox_ph_diagnostics.png", Caption = "Schoenfeld 残差比例风险假设检验", Data = SampleImageFactory.CoxDiagnostics() }
                ]
            },
            new PostDraft
            {
                Title = "ADAE 不良事件汇总与发生率条形图",
                Summary = "基于 CDISC ADAE 数据集按系统器官分类（SOC）和 CTCAE 分级汇总不良事件，输出发生率条形图与严重程度分布。",
                Author = "苏晚晴",
                Category = "临床试验",
                Tags = ["CDISC", "ADAE", "安全性分析", "CTCAE"],
                FileName = "adae_summary.sas",
                CreatedAt = now.AddDays(-5).AddHours(-4),
                UpdatedAt = now.AddDays(-2).AddHours(-1),
                SeedViews = 97,
                SeedFavorite = false,
                Notes = "安全性分析通常以治疗期出现的不良事件（TEAE）为分母。先用 PROC SQL 将 ADAE 与治疗组、发生率合并，再用 PROC FREQ 生成按 SOC 和 PT 的频数表。发生率的分子是受试者数而非事件数，需先按 USUBJID 去重。",
                Code = """
                    /*=============================================================
                      项目：REPORT-301 安全性分析 - 不良事件汇总
                      数据：ADAE（CDISC ADaM），按 SOC / PT 统计受试者例数与百分比
                    =============================================================*/
                    proc sql;
                        create table work.adae_tea as
                        select distinct usubjid, trt, aebodsys, aedecod, aetoxgr
                        from adam.adae
                        where trtemfl = 'Y';
                    quit;

                    /* 按系统器官分类汇总发生率（分母为安全性分析集） */
                    proc sql;
                        create table work.soc_sum as
                        select a.aebodsys,
                               sum(a.trt = 1) / count(distinct s.usubjid) * 100 as rate_trt,
                               sum(a.trt = 2) / count(distinct s.usubjid) * 100 as rate_pbo
                        from (select distinct usubjid, trt, aebodsys from work.adae_tea) a
                        left join adam.adsl s on a.usubjid = s.usubjid
                        group by a.aebodsys
                        having max(rate_trt, rate_pbo) >= 10
                        order by rate_trt desc;
                    quit;

                    /* 严重程度分布：按 CTCAE 分级统计 */
                    proc freq data=work.adae_tea noprint;
                        tables aedecod * aetoxgr / out=work.severity;
                    run;

                    ods graphics on / reset=all imagename="adae_overview"
                                       width=13cm height=8cm;
                    title1 "不良事件发生率（按系统器官分类）";
                    title2 "安全性分析集 · 试验组 vs 对照组 · 发生率 ≥ 10%";

                    proc sgplot data=work.soc_sum;
                        yaxis label="系统器官分类（SOC）" discreteorder=data reverse;
                        xaxis label="发生率（%）" grid;
                        hbarparm category=aebodsys response=rate_trt / group=trt
                                 groupdisplay=cluster barwidth=0.36;
                        hbarparm category=aebodsys response=rate_pbo / group=trt
                                 groupdisplay=cluster barwidth=0.36;
                        keylegend / location=inside position=topright across=2;
                    run;
                    """,
                Images =
                [
                    new ImageDraft { FileName = "adae_overview.png", Caption = "按系统器官分类的不良事件发生率", Data = SampleImageFactory.AeOverview() },
                    new ImageDraft { FileName = "adae_severity.png", Caption = "常见不良事件的 CTCAE 严重程度分布", Data = SampleImageFactory.AeSeverity() }
                ]
            },
            new PostDraft
            {
                Title = "重复测量数据的混合效应模型（MMRM）",
                Summary = "使用 PROC MIXED 拟合非结构化协方差结构的 MMRM，估计各访视点 LS 均值、组间差异及 95% 置信区间。",
                Author = "陈砚秋",
                Category = "统计建模",
                Tags = ["MMRM", "PROC MIXED", "重复测量", "LSMEANS"],
                FileName = "mmrm_lsmeans.sas",
                CreatedAt = now.AddDays(-4).AddHours(-5),
                UpdatedAt = now.AddDays(-3).AddHours(-2),
                SeedViews = 84,
                SeedFavorite = true,
                Notes = "MMRM 将访视视为分类变量，基线值作为协变量，治疗、访视及两者交互作为固定效应。REPEATED 语句使用 UN 结构并指定 SUBJECT=USUBJID。LSMEANS 的 CL 与 DIFF 选项给出各访视点估计值及组间差异，缺失数据在 MAR 假设下可直接使用。",
                Code = """
                    /*=============================================================
                      项目：REPORT-301 主要终点 MMRM 分析
                      模型：CHG = 基线 + 治疗 + 访视 + 治疗×访视
                      协方差：非结构化（UN），受试者内相关
                    =============================================================*/
                    proc sort data=adeff (where=(paramcd='PRIMARY' and avisitn in (0,4,8,12,16)))
                              out=work.mmrm;
                        by usubjid avisitn;
                    run;

                    ods output LSMeans   = work.lsmeans
                               Diffs     = work.diffs
                               FitStatistics = work.fit;

                    proc mixed data=work.mmrm method=reml;
                        class usubjid trt(ref='2') avisitn(ref='0');
                        model chg = base trt avisitn trt*avisitn / ddfm=kr;
                        repeated avisitn / subject=usubjid type=un;
                        lsmeans trt*avisitn / cl diff slice=avisitn;
                        estimate '第 16 周组间差异' trt 1 -1
                                 trt*avisitn 0 0 0 0 1  0 0 0 0 -1 / cl;
                        ods select LSMeans Diffs FitStatistics;
                    run;

                    /* LS 均值折线图（带 95% CI 误差棒） */
                    ods graphics on / reset=all imagename="mmrm_lsmeans"
                                       width=12cm height=8cm;
                    title1 "MMRM 模型 LS 均值及 95% CI";
                    title2 "主要终点较基线变化值 · 意向治疗人群";

                    proc sgplot data=work.lsmeans;
                        where trt in (1, 2);
                        series x=avisitn y=estimate / group=trt markers;
                        scatter x=avisitn y=estimate / group=trt yerrorupper=upper
                                yerrorlower=lower markerattrs=(size=8pt);
                        xaxis label="访视（周）" values=(0 4 8 12 16);
                        yaxis label="较基线变化值（LS Mean）" grid;
                        keylegend / location=inside position=topright across=1;
                    run;
                    """,
                Images =
                [
                    new ImageDraft { FileName = "mmrm_lsmeans.png", Caption = "MMRM 各访视点 LS 均值及 95% 置信区间", Data = SampleImageFactory.MmrmLsMeans() }
                ]
            },
            new PostDraft
            {
                Title = "实验室指标按访视的箱线图与参考范围",
                Summary = "对 ALT 等安全性实验室指标按访视绘制箱线图，并叠加正常参考范围阴影，快速识别异常值及趋势。",
                Author = "林知远",
                Category = "数据可视化",
                Tags = ["PROC SGPLOT", "箱线图", "实验室数据", "参考范围"],
                FileName = "lab_alt_boxplot.sas",
                CreatedAt = now.AddDays(-3).AddHours(-1),
                UpdatedAt = now.AddDays(-1).AddHours(-7),
                SeedViews = 73,
                SeedFavorite = false,
                Notes = "箱线图适合快速查看分布形态、离散程度和离群值。用 BAND 语句叠加参考范围，注意把 BAND 放在 VBOX 之前，避免遮挡箱体；STYLEATTRS 可以统一各组箱体的填充色。直方图用于查看基线分布是否右偏。",
                Code = """
                    /*=============================================================
                      项目：REPORT-301 实验室安全性数据可视化
                      指标：丙氨酸氨基转移酶（ALT，U/L）
                      参考范围：7 - 40 U/L
                    =============================================================*/
                    proc sort data=adlb (where=(paramcd='ALT' and avisitn in (0,4,8,12)
                                                and anl01fl='Y'))
                              out=work.alt;
                        by usubjid avisitn;
                    run;

                    data work.alt;
                        set work.alt;
                        length visit $12;
                        select (avisitn);
                            when (0)  visit = '基线';
                            when (4)  visit = '第 4 周';
                            when (8)  visit = '第 8 周';
                            when (12) visit = '第 12 周';
                            otherwise visit = '其他';
                        end;
                    run;

                    ods graphics on / reset=all imagename="lab_alt_boxplot"
                                       width=12cm height=8cm;
                    title1 "ALT 按访视的分布（U/L）";
                    title2 "安全性实验室数据 · 箱线图 · 阴影为正常参考范围 7–40 U/L";

                    proc sgplot data=work.alt;
                        band x=visit lower=7 upper=40 / fillattrs=(color=CXEAF7F1)
                                 transparency=0.1 name="ref";
                        vbox aval / category=visit group=visit
                                    fillattrs=(color=CXEDEAFB)
                                    medianattrs=(color=CX6D5BD0 thickness=2.5)
                                    whiskerattrs=(color=CX6D5BD0);
                        refline 40 / axis=y lineattrs=(pattern=shortdash color=CX2B8A6E)
                                    label="ULN 40";
                        xaxis label="访视" discreteorder=data;
                        yaxis label="ALT（U/L）" grid;
                        keylegend "ref" / location=inside position=topright title="参考范围";
                    run;

                    /* 基线分布直方图 */
                    ods graphics / imagename="lab_alt_histogram";
                    title1 "基线 ALT 分布与参考上限";
                    proc sgplot data=work.alt (where=(avisitn=0));
                        histogram aval / binwidth=10 showbins;
                        refline 40 / axis=x lineattrs=(pattern=shortdash color=CXD9534F)
                                    label="ULN = 40 U/L";
                        xaxis label="基线 ALT（U/L）";
                        yaxis label="受试者数" grid;
                    run;
                    """,
                Images =
                [
                    new ImageDraft { FileName = "lab_alt_boxplot.png", Caption = "ALT 按访视的箱线图与正常参考范围", Data = SampleImageFactory.LabBoxplot() },
                    new ImageDraft { FileName = "lab_alt_histogram.png", Caption = "基线 ALT 分布直方图与参考上限", Data = SampleImageFactory.LabHistogram() }
                ]
            },
            new PostDraft
            {
                Title = "肿瘤疗效瀑布图与最佳总体缓解",
                Summary = "从 ADRS 计算靶病灶直径之和的最佳变化率，绘制瀑布图并按 RECIST 1.1 汇总 BOR 与 ORR。",
                Author = "周明澈",
                Category = "肿瘤分析",
                Tags = ["肿瘤疗效", "瀑布图", "RECIST", "ORR"],
                FileName = "tumor_waterfall.sas",
                CreatedAt = now.AddDays(-2).AddHours(-3),
                UpdatedAt = now.AddHours(-9),
                SeedViews = 65,
                SeedFavorite = true,
                Notes = "瀑布图展示每例受试者靶病灶直径之和相对基线的最佳变化百分比，按 RECIST 1.1：≥ +20% 为 PD，≤ −30% 为 PR（需确认）。BOR 的汇总需要结合非靶病灶与新增病灶，不能仅凭靶病灶变化判断，因此最终以 ADRS 中的 BOR 参数为准。",
                Code = """
                    /*=============================================================
                      项目：REPORT-301 肿瘤疗效分析
                      数据：ADRS（疗效分析数据集），RECIST 1.1
                      输出：靶病灶最佳变化率瀑布图、BOR 构成与 ORR
                    =============================================================*/
                    proc sql;
                        create table work.target as
                        select usubjid, trt, avisitn, paramcd, aval, base, chg, pchg
                        from adam.adrs
                        where paramcd = 'LDIAM' and anl01fl = 'Y';
                    quit;

                    /* 每例受试者靶病灶直径之和的最佳变化率（最小 pchg） */
                    proc sql;
                        create table work.best_change as
                        select usubjid, trt, min(pchg) as best_pchg
                        from work.target
                        group by usubjid, trt;
                    quit;

                    /* 最佳总体缓解 BOR（以 ADRS 的 BOR 参数为准） */
                    proc sql;
                        create table work.bor as
                        select usubjid, trt, avalc as bor
                        from adam.adrs
                        where paramcd = 'BOR' and anl01fl = 'Y';
                    quit;

                    ods graphics on / reset=all imagename="tumor_waterfall"
                                       width=13cm height=8cm;
                    title1 "靶病灶最佳变化率瀑布图";
                    title2 "RECIST 1.1 · 可评估受试者 n = 36";

                    proc sgplot data=work.best_change;
                        vbarparm category=usubjid response=best_pchg /
                            group=best_pchg groupdisplay=cluster;
                        refline 20 / axis=y lineattrs=(pattern=shortdash color=CXD9534F)
                                     label="PD 阈值 +20%";
                        refline -30 / axis=y lineattrs=(pattern=shortdash color=CX0B7F70)
                                     label="PR 阈值 -30%";
                        yaxis label="最佳变化率（%）" grid;
                        xaxis display=(nolabel) fitpolicy=rotate;
                    run;

                    /* ORR = (CR + PR) / 可评估受试者数 */
                    proc freq data=work.bor noprint;
                        tables trt * bor / out=work.bor_count;
                    run;
                    """,
                Images =
                [
                    new ImageDraft { FileName = "tumor_waterfall.png", Caption = "靶病灶最佳变化率瀑布图", Data = SampleImageFactory.TumorWaterfall() },
                    new ImageDraft { FileName = "tumor_bor.png", Caption = "试验组与对照组的最佳总体缓解构成", Data = SampleImageFactory.TumorOrr() }
                ]
            }
        ];
    }
}
