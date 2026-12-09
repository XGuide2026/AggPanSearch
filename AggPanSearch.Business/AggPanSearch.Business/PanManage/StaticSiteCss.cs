using System;
using System.Collections.Generic;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述：静态资源站点内置样式生成（index.html / category.html 内联引用，与 assets/site.css 内容一致）。
    /// 布局：st-site-head（含标题/副标题/站内搜索框）→ st-page 左右两栏（左侧 st-cat-bar 分类粘性导航，右侧 st-main 内容区）。
    /// 分类 chips 为锚点链接，配合 html{scroll-behavior:smooth} 点击后平滑滚动到对应分类区块（.st-block）。
    /// 支持主题换肤：首个参数 theme 取 red/blue/green/dark（与后台"切换主题"一致），
    /// 通过令牌替换生成响应式的主题色（主色、渐变、浅色底、RGBA 光环等）。
    /// 独立文件便于单文件管理；导出 zip 时会把它写入 assets/site.css。
    /// </summary>
    public static class StaticSiteCss
    {
        /// <summary>主题配置：名称 → 主色 / 渐变次色 / RGB 三元组（用于 rgba() 半透明配色）</summary>
        private static readonly Dictionary<string, (string Primary, string Secondary, string Rgb)> ThemeMap =
            new Dictionary<string, (string, string, string)>(StringComparer.OrdinalIgnoreCase)
            {
                ["red"] = ("#ff6b6b", "#ff8e53", "255,107,107"),
                ["blue"] = ("#409eff", "#a0cfff", "64,158,255"),
                ["green"] = ("#0ea47a", "#8fd8c4", "14,164,122"),
                ["dark"] = ("#1f2430", "#4a5265", "31,36,48"),
            };

        /// <summary>默认主题（未识别主题名时回退到暖红）</summary>
        public const string DefaultTheme = "red";

        /// <summary>合法主题名列表（与后台"切换主题"一致，前端下拉禁用非法值）</summary>
        public static readonly string[] ThemeNames = { "red", "blue", "green", "dark" };

        /// <summary>根据主题构建站点样式。</summary>
        /// <param name="theme">主题名：red/blue/green/dark，非法值回退默认。</param>
        public static string Build(string theme)
        {
            if (!ThemeMap.TryGetValue((theme ?? string.Empty).Trim(), out var t))
            {
                t = ThemeMap[DefaultTheme];
            }
            return BuildCss(t.Primary, t.Secondary, t.Rgb);
        }

        /// <summary>主题色实质替换：把 CSS 模板中的三处硬编码色全部换成目标主题色。</summary>
        private static string BuildCss(string primary, string secondary, string rgb)
        {
            return CssTemplate
                .Replace("#ff8e53", secondary, StringComparison.Ordinal)
                .Replace("#ff6b6b", primary, StringComparison.Ordinal)
                .Replace("255,107,107", rgb, StringComparison.Ordinal);
        }

        /// <summary>CSS 模板（默认=暖红主题 red，构建时按主题令牌替换）</summary>
        private const string CssTemplate = @"*{margin:0;padding:0;box-sizing:border-box}
html{scroll-behavior:smooth}
body{font-family:'PingFang SC','Microsoft YaHei',Helvetica,Arial,sans-serif;color:#222;background:#fafafa;line-height:1.6}
a{text-decoration:none}

/* 顶部横幅 */
.st-site-head{background:linear-gradient(135deg,#ff6b6b 0%,#ff8e53 100%);color:#fff;padding:22px 16px 18px}
.st-site-head-inner{max-width:1180px;margin:0 auto;display:flex;flex-wrap:wrap;align-items:baseline;justify-content:center;text-align:center;column-gap:14px}
.st-site-title{font-size:26px;font-weight:700;letter-spacing:1px;line-height:1.4}
.st-site-sub{color:rgba(255,255,255,.9);margin-top:0;font-size:13px}

/* 站内搜索框（位于站点头部，标题下方独立一行、水平居中） */
.st-search{position:relative;display:flex;align-items:center;width:100%;max-width:440px;margin:18px auto 0}
.st-search-icon{position:absolute;left:14px;color:rgba(255,255,255,.85);pointer-events:none;flex:none}
.st-search input{width:100%;height:40px;padding:0 16px 0 40px;border:0;border-radius:999px;background:rgba(255,255,255,.18);color:#fff;font-size:14px;outline:none;transition:background .2s ease}
.st-search input::placeholder{color:rgba(255,255,255,.78)}
.st-search input:focus{background:rgba(255,255,255,.32)}

/* 页面容器：左右两栏（左侧分类导航 + 右侧内容），宽度 1180px */
.st-page{max-width:1180px;margin:0 auto;padding:20px 16px 40px;box-sizing:border-box;display:flex;align-items:flex-start;gap:20px}

/* 左侧分类导航栏：沾性定位，跟随滚动 */
.st-cat-bar{flex:0 0 200px;width:200px;position:sticky;top:20px;background:#fff;border-radius:12px;padding:16px 14px 20px;box-shadow:0 2px 8px rgba(0,0,0,.05);scroll-margin-top:20px}
.st-cat-bar-head{display:inline-block;font-size:15px;font-weight:600;line-height:1.4;color:#222;padding:0 0 6px;border-bottom:5px solid #ff6b6b;border-radius:0 0 3px 3px;margin-bottom:12px}
.st-cat-chips{display:flex;flex-direction:column;gap:8px}
.st-cat-chip{display:inline-flex;align-items:center;gap:6px;padding:8px 12px;border-radius:10px;font-size:13px;color:#666;border:1px solid #f0f0f0;transition:all .2s ease}
.st-cat-chip .st-cat-count{flex:0 0 auto;padding:0 6px;border-radius:999px;font-size:11px;line-height:16px;color:#ff6b6b;background:rgba(255,107,107,.12)}
.st-cat-chip:hover{color:#ff6b6b;border-color:#ff6b6b}
.st-cat-chip.active{color:#fff;background:linear-gradient(135deg,#ff6b6b,#ff8e53);border-color:transparent}
.st-cat-chip.active .st-cat-count{color:#fff;background:rgba(255,255,255,.28)}

/* 右侧主内容区 */
.st-main{flex:1 1 auto;min-width:0;scroll-margin-top:16px}

/* 内容卡 */
.st-content{background:#fff;border-radius:12px;padding:20px;box-shadow:0 2px 8px rgba(0,0,0,.05)}
.st-content-head{display:inline-block;font-size:15px;font-weight:600;line-height:1.4;color:#222;margin:0 0 16px;padding:0 0 3px;border-bottom:5px solid #ff6b6b;border-radius:0}

/* 资源图文卡片：多列瀑布流（与前台 .uf-list 一致） */
.st-list{columns:3;column-gap:16px}
.st-item{position:relative;display:flex;flex-direction:column;gap:10px;min-height:128px;-webkit-column-break-inside:avoid;break-inside:avoid;page-break-inside:avoid;margin-bottom:16px;padding:14px 16px 16px;background:#fff;border:1px solid #f0f0f0;border-radius:14px;box-shadow:0 2px 8px rgba(0,0,0,.04);color:#222;transition:transform .2s ease,box-shadow .2s ease,border-color .2s ease}
.st-list > .st-item:last-child{margin-bottom:0}
.st-item:hover{transform:translateY(-3px);border-color:#ff6b6b;box-shadow:0 8px 24px rgba(255,107,107,.16)}

/* 预览图：无图时显示主题色渐变占位（网盘名） */
.st-thumb{width:100%;margin:0;overflow:hidden;border-radius:10px;background:linear-gradient(145deg,rgba(255,107,107,.16),rgba(255,107,107,.04));display:flex;align-items:center;justify-content:center}
.st-thumb-img{display:block;width:100%;height:auto;min-height:120px;max-height:520px;object-fit:contain;background:#fff;transition:transform .45s cubic-bezier(.22,.61,.36,1)}
.st-item:hover .st-thumb-img{transform:scale(1.02)}
.st-thumb-ph{padding:70px 0;font-size:18px;font-weight:700;letter-spacing:3px;color:rgba(255,107,107,.45);user-select:none}

.st-title{font-size:15px;font-weight:600;line-height:1.5;color:#222;word-break:break-all;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}
.st-cat{align-self:flex-start;max-width:100%;padding:2px 10px;border-radius:999px;font-size:11px;line-height:1.6;color:#ff6b6b;background:rgba(255,107,107,.1);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.st-desc{font-size:12px;line-height:1.6;color:#999;word-break:break-all;white-space:pre-wrap;display:-webkit-box;-webkit-line-clamp:3;-webkit-box-orient:vertical;overflow:hidden}
.st-meta{display:flex;flex-wrap:wrap;align-items:center;gap:8px;font-size:12px;color:#999}
.st-badge-pan{padding:2px 8px;border-radius:6px;background:rgba(255,107,107,.1);color:#ff6b6b;font-size:11px}

/* 卡片底部：复制链接 / 打开链接 */
.st-item-foot{display:flex;align-items:center;justify-content:flex-end;gap:8px;margin-top:auto;padding-top:10px;border-top:1px dashed #f0f0f0}
.st-item .st-copy{flex-shrink:0;padding:4px 12px;border:1px solid rgba(255,107,107,.45);border-radius:999px;background:transparent;color:#ff6b6b;font-size:12px;cursor:pointer;transition:all .2s ease}
.st-item .st-copy:hover{background:rgba(255,107,107,.08);border-color:#ff6b6b}
.st-item .st-act{flex-shrink:0;padding:4px 12px;border-radius:999px;color:#fff;background:linear-gradient(135deg,#ff6b6b,#ff8e53);font-size:12px;transition:opacity .2s ease}
.st-item:hover .st-act{opacity:.88}

/* 分类区块（category.html 锚点 section） */
.st-block{margin-top:26px;scroll-margin-top:16px}
.st-block:first-child{margin-top:0}
.st-block .st-content{margin-top:0}

/* 搜索空结果提示 */
.st-empty{text-align:center;color:#9aa2b0;font-size:13px;padding:56px 16px;background:#fff;border-radius:12px;box-shadow:0 2px 8px rgba(0,0,0,.05);margin-top:20px}

/* 页脚 */
.st-site-foot{text-align:center;color:#9aa2b0;font-size:12px;padding:26px 16px 30px;border-top:1px solid #f0f0f0;margin-top:20px}

/* 回到顶部按钮：固定右下角，滚动后淡入，点击平滑回顶 */
.st-top-btn{position:fixed;right:24px;bottom:36px;width:44px;height:44px;border:0;border-radius:50%;cursor:pointer;display:flex;align-items:center;justify-content:center;color:#fff;background:linear-gradient(135deg,#ff6b6b,#ff8e53);box-shadow:0 4px 14px rgba(255,107,107,.35);opacity:0;visibility:hidden;transform:translateY(10px);transition:opacity .25s ease,visibility .25s ease,transform .25s ease;z-index:99}
.st-top-btn.show{opacity:1;visibility:visible;transform:translateY(0)}
.st-top-btn:hover{opacity:.9}

@media(max-width:992px){.st-list{columns:2}}
@media(max-width:768px){.st-page{flex-direction:column}.st-cat-bar{position:static;flex:auto;width:100%}.st-cat-chips{flex-direction:row;flex-wrap:wrap;gap:6px}.st-main{flex:auto;width:100%}}
@media(max-width:640px){.st-list{columns:1}.st-cat-bar{padding:14px}.st-cat-chips{gap:6px}.st-cat-chip{font-size:12px}.st-site-title{font-size:22px}}
";
    }
}