using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using AggPanSearch.Entity.PanManage;
using AggPanSearch.Model.Param.PanManage;
using AggPanSearch.Service.PanManage;
using AggPanSearch.Util;

namespace AggPanSearch.Business.PanManage
{
    /// <summary>
    /// 描 述：静态资源站点生成器（前台"一键搭建静态资源站点"面板）。
    /// 数据源：pan_source_share 转存分享记录（该手机号 + 该网盘Cookie记录下已转存分享的资源）；
    /// 输出目录：App_Data/static-sites/{mobile}/{recordId}/，含 index.html + category.html + assets/site.css。
    /// category.html 为单页 + 锚点形态：顶部锚点导航，页内每个分类一个 section（id=cat-N），样式内联与 site.css 一致。
    /// </summary>
    public static class StaticSiteGenerator
    {
        private static readonly string[] PanNames = "夸克,阿里云,百度,UC,迅雷,123云盘,115,天翼,移动,磁力,光鸭".Split(',');

        public sealed class GenerateResult
        {
            public bool Success { get; set; }
            public string Message { get; set; } = string.Empty;
            public string SiteDir { get; set; } = string.Empty;
            public int ItemCount { get; set; }
            public int CategoryCount { get; set; }
        }

        private sealed class CategoryBlock
        {
            public int Index;
            public string Name = string.Empty;
            public List<PanSourceShareEntity> Items = new List<PanSourceShareEntity>();
        }

        public static async Task<GenerateResult> GenerateAsync(string mobile, long recordId, string siteName, string theme = StaticSiteCss.DefaultTheme, bool hideEmptyCategories = false)
        {
            var result = new GenerateResult();
            if (string.IsNullOrWhiteSpace(mobile) || recordId <= 0)
            {
                result.Message = "参数错误";
                return result;
            }

            // 1. 取数据：该用户 + 该网盘Cookie记录下的转存分享记录（非软删除）
            List<PanSourceShareEntity> shares;
            try
            {
                shares = await new PanSourceShareService().FindListByMobileAndExport(mobile, recordId);
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                result.Message = "查询转存分享记录失败，请稍后重试";
                return result;
            }
            shares = shares ?? new List<PanSourceShareEntity>();
            if (shares.Count == 0)
            {
                result.Message = "该手机号在该网盘Cookie下暂无已转存分享的资源，请先使用「一键转存并分享」";
                return result;
            }

            // 2. 分类名称映射（读取失败不影响生成，分类名缺失的资源归入「未分类」）
            var categoryNameMap = new Dictionary<long, string>();
            try
            {
                var catObj = await new PanSourceCategoryBLL().GetList(new PanSourceCategoryListParam());
                if (catObj != null && catObj.Data != null)
                {
                    foreach (var c in catObj.Data)
                    {
                        if (c == null || c.Id == null || c.Id.Value <= 0) continue;
                        string name = (c.Name ?? string.Empty).Trim();
                        if (name.Length > 0 && !categoryNameMap.ContainsKey(c.Id.Value))
                            categoryNameMap[c.Id.Value] = name;
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
            }

            // 3. 分组：未绑定分类（null/0/名缺失）归入「未分类」，按名称排序，「未分类」固定末尾
            const string unclassified = "未分类";
            var blocks = new List<CategoryBlock>();
            var indexByName = new Dictionary<string, CategoryBlock>();
            foreach (var item in shares)
            {
                if (item == null) continue;
                string name = string.Empty;
                if (item.SourceCategoryId.HasValue && item.SourceCategoryId.Value > 0
                    && categoryNameMap.TryGetValue(item.SourceCategoryId.Value, out string rname))
                {
                    name = rname;
                }
                if (name.Length == 0) name = unclassified;
                if (!indexByName.TryGetValue(name, out CategoryBlock block))
                {
                    block = new CategoryBlock { Name = name };
                    block.Items.Add(item);
                    indexByName[name] = block;
                    blocks.Add(block);
                }
                else
                {
                    block.Items.Add(item);
                }
            }
            // 补全空分类：categoryNameMap 中未被资源命中的分类也加入导航（数量显示 0，保证分类导航完整）。
            // 选择「不显示无资源分类」时不补全空分类，并过滤掉分组后仍无资源的分类（不含「未分类」自身，未分类有资源才保留）。
            if (!hideEmptyCategories)
            {
                foreach (var catName in categoryNameMap.Values.Distinct(StringComparer.Ordinal))
                {
                    if (indexByName.ContainsKey(catName)) continue;
                    var block = new CategoryBlock { Name = catName };
                    indexByName[catName] = block;
                    blocks.Add(block);
                }
            }
            if (hideEmptyCategories)
            {
                blocks.RemoveAll(b => b.Items.Count == 0);
            }
            int anchor = 0;
            foreach (var b in blocks.OrderBy(b => b.Name == unclassified ? 1 : 0).ThenBy(b => b.Name, StringComparer.Ordinal))
            {
                anchor += 1;
                b.Index = anchor;
            }

            // 4. 写文件
            string siteDir = GetSiteDir(mobile, recordId);
            try
            {
                Directory.CreateDirectory(Path.Combine(siteDir, "assets"));
                string indexHtml = BuildIndexHtml(siteName, blocks, shares.Count, TotalSizeMb(shares));
                string categoryHtml = BuildCategoryHtml(siteName, blocks, shares.Count, TotalSizeMb(shares));
                File.WriteAllText(Path.Combine(siteDir, "index.html"), indexHtml, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(siteDir, "category.html"), categoryHtml, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(siteDir, "assets", "site.css"), StaticSiteCss.Build(theme), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex);
                result.Message = "写入站点失败，请稍后重试";
                return result;
            }

            result.Success = true;
            result.Message = "站点生成成功";
            result.SiteDir = siteDir;
            result.ItemCount = shares.Count;
            result.CategoryCount = blocks.Count;
            return result;
        }

        /// <summary>
        /// 计算站点输出目录：App_Data/static-sites/{mobile}/{recordId:D18}/。
        /// 控制器预览/导出/静态资源接口共用该规则，保证与生成路径一致。
        /// </summary>
        public static string GetSiteDir(string mobile, long recordId)
        {
            return Path.Combine(
                GlobalContext.HostingEnvironment.ContentRootPath,
                "App_Data", "static-sites", mobile ?? string.Empty, recordId.ToString("D18"));
        }

        /// <summary>HTML 转义</summary>
        private static string Enc(string value) => WebUtility.HtmlEncode(value ?? string.Empty);

        /// <summary>网盘类型名称</summary>
        private static string PanName(int? isType)
        {
            int i = isType ?? -1;
            return i >= 0 && i < PanNames.Length ? PanNames[i] : "网盘";
        }

        /// <summary>文件大小：单位 M（NULL/0 显示未知），>=1024 显示 G</summary>
        private static string FormatSize(int? size)
        {
            if (!size.HasValue || size.Value <= 0) return "未知";
            return size.Value >= 1024 ? (size.Value / 1024.0).ToString("0.##") + "G" : size.Value + "M";
        }

        /// <summary>资源总容量（MB）：逐条累加 FileSize，仅计有效值</summary>
        private static int TotalSizeMb(List<PanSourceShareEntity> shares)
        {
            int sum = 0;
            foreach (var s in shares)
            {
                if (s != null && s.FileSize.HasValue && s.FileSize.Value > 0) sum += s.FileSize.Value;
            }
            return sum;
        }

        /// <summary>
        /// 资源图片：库中可能以 ; / , / | 分隔存多张，列表只取第一张；
        /// 相对路径（无前导 / 且非 url/data:）补前导斜杠，与前台 _ResourceList 处理一致。
        /// </summary>
        private static string FirstImage(PanSourceShareEntity item)
        {
            string raw = (item.VodPic ?? string.Empty).Trim();
            if (raw.Length == 0) return string.Empty;
            string first = raw.Split(new[] { ';', ',', '|' }, StringSplitOptions.RemoveEmptyEntries)
                             .Select(p => p.Trim()).FirstOrDefault() ?? string.Empty;
            if (first.Length == 0) return string.Empty;
            if (!first.StartsWith("/")
                && !first.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                && !first.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                first = "/" + first;
            }
            return first;
        }

        /// <summary>分类 chips 导航（锚点：isRoot=true 时同页 #cat-N，否则指向 category.html#cat-N）</summary>
        private static string BuildChips(List<CategoryBlock> blocks, bool isRoot)
        {
            string prefix = isRoot ? string.Empty : "category.html";
            var sb = new StringBuilder();
            foreach (var b in blocks)
            {
                sb.Append("<a class=\"st-cat-chip\" href=\"").Append(prefix).Append("#cat-").Append(b.Index).Append("\">")
                  .Append(Enc(b.Name))
                  .Append("<span class=\"st-cat-count\">").Append(b.Items.Count).Append("</span></a>");
            }
            return sb.ToString();
        }

        /// <summary>站内搜索框（置于站点头部 st-site-head 内）</summary>
        private static string BuildSearchBox()
        {
            return "<div class=\"st-search\"><svg class=\"st-search-icon\" viewBox=\"0 0 24 24\" width=\"16\" height=\"16\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\"><circle cx=\"11\" cy=\"11\" r=\"8\"></circle><line x1=\"21\" y1=\"21\" x2=\"16.65\" y2=\"16.65\"></line></svg>"
                 + "<input id=\"stSearchInput\" type=\"text\" autocomplete=\"off\" spellcheck=\"false\" placeholder=\"搜索资源（标题 / 描述 / 分类）\" aria-label=\"搜索资源\">"
                 + "</div>";
        }

        /// <summary>回到顶部按钮（固定右下角，点击平滑回顶，由 BuildSearchScript 挂滚动监听）</summary>
        private static string BuildTopButton()
        {
            return "<button class=\"st-top-btn\" id=\"stTopBtn\" type=\"button\" aria-label=\"回到顶部\">"
                 + "<svg viewBox=\"0 0 24 24\" width=\"20\" height=\"20\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2.4\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\"><path d=\"M12 19V5\"></path><path d=\"m5 12 7-7 7 7\"></path></svg>"
                 + "</button>";
        }

        /// <summary>
        /// 站内交互脚本（挂在 body 末尾）：
        /// 1. 回到顶部按钮（>400px 显示，点击平滑回顶）；
        /// 2. 复制链接：点击 .st-copy 按钮，将对应 .st-item 的 data-url 复制到剪贴板；
        /// 3. .st-cat-chip 同页锚点平滑滚动；
        /// 4. 站内搜索：按关键词实时过滤 .st-item 卡片，隐藏无匹配分类区块（.st-block），全部无匹配显示空提示。
        /// </summary>
        private static string BuildSearchScript()
        {
            return "<script>(function(){"
                 + "function getTop(){return window.pageYOffset||document.documentElement.scrollTop||document.body.scrollTop||0;}"
                 + "function smoothScrollTo(targetY){"
                 + "var startY=getTop(),diff=targetY-startY;if(Math.abs(diff)<2)return;"
                 + "var dur=420,start=null,html=document.documentElement;"

                 // 自定义 rAF 平滑滚动：不依赖 scrollIntoView/CSS scroll-behavior，
                 // 系统开启"减少动态效果"时浏览器会忽略 behavior:'smooth'，这里强制有滑动动画。
                 // 动画期间须临时禁用 CSS scroll-behavior:smooth，否则每帧 scrollTo 被二次平滑化导致动画卡顿。
                 + "var prevBh=html.style.scrollBehavior;if(prevBh!=='auto'){html.style.scrollBehavior='auto';}"
                 + "function easeOutQuad(t){return t*(2-t);}"
                 + "function step(ts){if(start===null){start=ts;}"
                 + "var p=Math.min((ts-start)/dur,1);"
                 + "window.scrollTo(0,startY+diff*easeOutQuad(p));"
                 + "if(p<1){requestAnimationFrame(step);}else{html.style.scrollBehavior=prevBh;}}"
                 + "requestAnimationFrame(step);}"
                 + "function scrollToEl(el){"
                 + "var y=el.getBoundingClientRect().top+getTop()-14;"
                 + "if(y<0)y=0;smoothScrollTo(y);}"
                 + "var topBtn=document.getElementById('stTopBtn');"
                 + "if(topBtn){var tShow=function(){topBtn.classList.toggle('show',getTop()>400);};"
                 + "window.addEventListener('scroll',tShow,{passive:true});tShow();"
                 + "topBtn.addEventListener('click',function(){smoothScrollTo(0);});}"
                 + "document.addEventListener('click',function(e){"
                 + "var t=e.target;"
                 + "while(t&&t!==document){if(t.classList&&t.classList.contains('st-cat-chip')){"
                 + "var href=t.getAttribute('href')||'';if(href.charAt(0)==='#'){e.preventDefault();"
                 + "var el=document.getElementById(href.slice(1));if(el){"
                 + "if(history.replaceState){history.replaceState(null,'',location.pathname+location.search+href);}"
                 + "scrollToEl(el);}"
                 + "}return;}"
                 + "if(t.classList&&t.classList.contains('st-copy')){"
                 + "var card=t.closest('.st-item'),url=card?card.getAttribute('data-url'):'';if(url){"
                 + "var done=function(){var ot=t.textContent;t.textContent='已复制';setTimeout(function(){t.textContent=ot;},1200);};"
                 + "if(navigator.clipboard&&navigator.clipboard.writeText){navigator.clipboard.writeText(url).then(done).catch(function(){leafCopy(url,done);});}else{leafCopy(url,done);}"
                 + "}return;}t=t.parentNode;}});"
                 + "function leafCopy(str,cb){var ta=document.createElement('textarea');ta.value=str;ta.style.position='fixed';ta.style.opacity='0';document.body.appendChild(ta);ta.select();try{document.execCommand('copy');cb();}catch(err){}document.body.removeChild(ta);}"
                 + "var input=document.getElementById('stSearchInput');if(!input)return;"
                 + "function matches(el,q){if(q==='')return true;return el.textContent.toLowerCase().indexOf(q)!==-1;}"
                 + "input.addEventListener('input',function(){"
                 + "var q=input.value.trim().toLowerCase(),total=0,left=0;"
                 + "var items=document.querySelectorAll('.st-item');"
                 + "for(var i=0;i<items.length;i++){total++;if(matches(items[i],q)){items[i].style.display='';left++;}else{items[i].style.display='none';}}"
                 + "var blocks=document.querySelectorAll('.st-block');"
                 + "for(var j=0;j<blocks.length;j++){var its=blocks[j].querySelectorAll('.st-item'),has=false;"
                 + "for(var k=0;k<its.length;k++){if(its[k].style.display!=='none'){has=true;break;}}"
                 + "blocks[j].style.display=has?'':'none';}"
                 + "var empty=document.getElementById('stSearchEmpty');"
                 + "if(empty){empty.style.display=(q!==''&&left===0)?'block':'none';}"
                 + "});"
                 + "if(location.hash&&document.getElementById(location.hash.slice(1))){"
                 + "setTimeout(function(){var el=document.getElementById(location.hash.slice(1));if(el){scrollToEl(el);}},80);}"
                 + "})();</script>";
        }

        private static string BuildItemHtml(PanSourceShareEntity item, string catName)
        {
            string img = FirstImage(item);
            string url = Enc(item.Url ?? string.Empty);
            string title = Enc(item.Title ?? string.Empty);
            var sb = new StringBuilder(256);
            sb.Append("<div class=\"st-item\" data-url=\"").Append(url).Append("\">");
            if (img.Length > 0)
            {
                sb.Append("<div class=\"st-thumb\"><img class=\"st-thumb-img\" src=\"").Append(Enc(img))
                  .Append("\" alt=\"").Append(title).Append("\" loading=\"lazy\" decoding=\"async\"></div>");
            }
            else
            {
                sb.Append("<div class=\"st-thumb\"><span class=\"st-thumb-ph\">")
                  .Append(Enc(PanName(item.IsType))).Append("</span></div>");
            }
            sb.Append("<div class=\"st-title\">").Append(title).Append("</div>");
            if (!string.IsNullOrWhiteSpace(catName))
            {
                sb.Append("<div class=\"st-cat\">").Append(Enc(catName)).Append("</div>");
            }
            string desc = (item.VodContent ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            if (desc.Length > 120) desc = desc.Substring(0, 120) + "…";
            if (desc.Length > 2)
            {
                sb.Append("<div class=\"st-desc\">").Append(Enc(desc)).Append("</div>");
            }
            sb.Append("<div class=\"st-meta\"><span class=\"st-badge-pan\">")
              .Append(Enc(PanName(item.IsType))).Append("</span>");
            if (!string.IsNullOrWhiteSpace(item.Code))
                sb.Append("<span>提取码 ").Append(Enc(item.Code.Trim())).Append("</span>");
            if (item.FileCount.HasValue && item.FileCount.Value > 0)
                sb.Append("<span>").Append(item.FileCount.Value).Append(" 个文件</span>");
            sb.Append("<span>").Append(Enc(FormatSize(item.FileSize))).Append("</span>");
            if (item.BaseCreateTime.HasValue)
                sb.Append("<span>").Append(item.BaseCreateTime.Value.ToString("MM-dd")).Append("</span>");
            sb.Append("</div><div class=\"st-item-foot\"><button class=\"st-copy\" type=\"button\" data-copy=\"").Append(url).Append("\">复制链接</button>")
              .Append("<a class=\"st-act\" href=\"").Append(url).Append("\" target=\"_blank\" rel=\"noopener noreferrer\">打开链接</a></div></div>");
            return sb.ToString();
        }

        private static string BuildIndexHtml(string siteName, List<CategoryBlock> blocks, int total, int totalSizeMb)
        {
            string name = Enc(string.IsNullOrWhiteSpace(siteName) ? "我的资源站" : siteName);
            var sb = new StringBuilder(1024);
            sb.AppendLine("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            sb.AppendLine("<title>").Append(name).AppendLine(" - 网盘资源站</title>");
            sb.AppendLine("<link rel=\"stylesheet\" href=\"assets/site.css\"></head><body>");
            sb.AppendLine("<header class=\"st-site-head\"><div class=\"st-site-head-inner\">");
            sb.AppendLine("<h1 class=\"st-site-title\">").Append(name).AppendLine("</h1>");
            sb.AppendLine("<p class=\"st-site-sub\">共 ").Append(total)
              .Append(" 个精选网盘资源 · 总容量 ").Append(FormatSize(totalSizeMb)).AppendLine("</p>");
            sb.AppendLine("</div>");
            sb.Append(BuildSearchBox());
            sb.AppendLine("</header>");
            sb.AppendLine("<div class=\"st-page\"><aside class=\"st-cat-bar\"><div class=\"st-cat-bar-head\">资源分类</div><div class=\"st-cat-chips\">");
            sb.Append("<a class=\"st-cat-chip active\" href=\"category.html#top\">全部资源<span class=\"st-cat-count\">").Append(total).Append("</span></a>");
            sb.AppendLine(BuildChips(blocks, isRoot: false));
            sb.AppendLine("</div></aside><main class=\"st-main\" id=\"top\"><div class=\"st-content\">");
            sb.AppendLine("<h2 class=\"st-content-head\">全部资源</h2><div class=\"st-list\">");
            foreach (var b in blocks)
            {
                foreach (var item in b.Items) sb.Append(BuildItemHtml(item, b.Name));
            }
            sb.AppendLine("</div></div><div class=\"st-empty\" id=\"stSearchEmpty\" style=\"display:none\">未找到匹配的资源，换个关键词试试</div></main></div>");
            sb.AppendLine("<footer class=\"st-site-foot\">本站由资源导航工具生成 · 数据更新于 ")
              .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).AppendLine("</footer>");
            sb.Append(BuildTopButton());
            sb.Append(BuildSearchScript());
            sb.AppendLine("</body></html>");
            return sb.ToString();
        }

        private static string BuildCategoryHtml(string siteName, List<CategoryBlock> blocks, int total, int totalSizeMb)
        {
            string name = Enc(string.IsNullOrWhiteSpace(siteName) ? "我的资源站" : siteName);
            var sb = new StringBuilder(2048);
            sb.AppendLine("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            sb.AppendLine("<title>资源分类 - ").Append(name).AppendLine("</title>");
            sb.AppendLine("<link rel=\"stylesheet\" href=\"assets/site.css\"></head><body>");
            sb.AppendLine("<header class=\"st-site-head\"><div class=\"st-site-head-inner\">");
            sb.AppendLine("<h1 class=\"st-site-title\">").Append(name).AppendLine("</h1>");
            sb.AppendLine("<p class=\"st-site-sub\">全站共 ").Append(total)
              .Append(" 个资源 · 总容量 ").Append(FormatSize(totalSizeMb)).AppendLine("，点击左侧分类可快速定位</p>");
            sb.AppendLine("</div>");
            sb.Append(BuildSearchBox());
            sb.AppendLine("</header>");
            sb.AppendLine("<div class=\"st-page\"><aside class=\"st-cat-bar\"><div class=\"st-cat-bar-head\">资源分类</div><div class=\"st-cat-chips\">");
            sb.Append("<a class=\"st-cat-chip active\" href=\"#top\">全部资源<span class=\"st-cat-count\">").Append(total).Append("</span></a>");
            sb.AppendLine(BuildChips(blocks, isRoot: true));
            sb.AppendLine("</div></aside><main class=\"st-main\" id=\"top\">");
            foreach (var b in blocks)
            {
                sb.Append("<section class=\"st-block\" id=\"cat-").Append(b.Index).Append("\"><div class=\"st-content\">");
                sb.Append("<h2 class=\"st-content-head\">").Append(Enc(b.Name))
                  .Append("<span class=\"st-cat-count\">").Append(b.Items.Count).Append(" 个资源</span></h2>");
                sb.Append("<div class=\"st-list\">");
                foreach (var item in b.Items) sb.Append(BuildItemHtml(item, b.Name));
                sb.AppendLine("</div></div></section>");
            }
            sb.AppendLine("<div class=\"st-empty\" id=\"stSearchEmpty\" style=\"display:none\">未找到匹配的资源，换个关键词试试</div></main></div>");
            sb.AppendLine("<footer class=\"st-site-foot\">本站由资源导航工具生成 · 数据更新于 ")
              .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm")).AppendLine("</footer>");
            sb.Append(BuildTopButton());
            sb.Append(BuildSearchScript());
            sb.AppendLine("</body></html>");
            return sb.ToString();
        }
    }
}