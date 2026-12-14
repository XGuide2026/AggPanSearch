using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AggPanSearch.PanTool.Quark;
using Newtonsoft.Json.Linq;
using static AggPanSearch.PanTool.Probe.ShareProbeHttp;

namespace AggPanSearch.PanTool.Probe;

/// <summary>
/// 夸克分享链接有效性探测器（无需夸克 Cookie，公开分享页探测）。
/// 协议：POST drive-h token 接口换 stoken（code=0 有效 / 41008 需提取码 / 41004、41010、41011 失效），
/// 再 GET drive-pc detail 接口确认分享状态（share_status / partial_violation / is_expire / 文件列表）。
/// 前台批量链接检测（PanLinkCheckService）与需要预检夸克链接的场景统一走这里。
/// </summary>
public static class QuarkShareProbe
{
    private const string TokenApi = "https://drive-h.quark.cn/1/clouddrive/share/sharepage/token";
    private const string DetailApiBase = "https://drive-pc.quark.cn/1/clouddrive/share/sharepage/detail";
    private const string Origin = "https://pan.quark.cn";

    /// <summary>探测夸克分享链接有效性。</summary>
    /// <param name="shareUrl">分享链接（可带 ?pwd= 提取码）。</param>
    /// <param name="password">提取码（链接自带时优先用链接内的）。</param>
    public static async Task<ShareProbeResult> ProbeAsync(string shareUrl, string password, CancellationToken token)
    {
        if (!QuarkShareLink.TryParse(shareUrl, password, out QuarkShareLink link, out string parseError))
        {
            return Result(ShareProbeState.Uncertain, parseError);
        }

        // Step1: 获取访问令牌（code=0 表示分享链接有效；41008=需提取码）
        var tokenBody = new JObject
        {
            ["pwd_id"] = link.PwdId,
            ["passcode"] = link.Passcode,
            ["support_visit_limit_private_share"] = true,
        };
        var tokenHeaders = new Dictionary<string, string>
        {
            ["origin"] = Origin,
            ["referer"] = Origin + "/",
        };
        HttpResult tokenResp = await FetchAsync(HttpMethod.Post, TokenApi, tokenBody.ToString(), null, tokenHeaders, token)
            .ConfigureAwait(false);
        if (tokenResp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, tokenResp.Error);
        }
        if (tokenResp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "请求失败");
        }
        if (!TryParseJson(tokenResp.Content, out JObject shareToken))
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }

        int code = ValueInt(shareToken["code"]);
        switch (code)
        {
            case 0:
                break;
            case 41008:
                return Result(ShareProbeState.Locked, "需要提取码");
            case 41004:
            case 41010:
            case 41011:
                return Result(ShareProbeState.Bad, "链接失效");
            default:
                string msg = ValueStr(shareToken["message"]);
                if (ContainsAny(msg, "不存在", "失效", "违规", "过期", "取消", "封禁", "审核", "屏蔽", "限制查看"))
                {
                    return Result(ShareProbeState.Bad, msg);
                }
                if (ContainsAny(msg, "提取码", "密码"))
                {
                    return Result(ShareProbeState.Locked, msg);
                }
                return Result(ShareProbeState.Uncertain, msg.Length > 0 ? msg : "无法确认链接状态");
        }

        int tokenStatus = ValueInt(shareToken["status"]);
        if (tokenStatus != 0 && tokenStatus != 200)
        {
            return Result(ShareProbeState.Bad, Coalesce(ValueStr(shareToken["message"]), "分享链接失效或不存在"));
        }

        string stoken = ValueStr(shareToken["data"]?["stoken"]);
        if (stoken.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "访问令牌缺失");
        }

        // Step2: 拉取分享详情，有文件列表即视为有效
        string detailUrl = DetailApiBase
            + "?pwd_id=" + Uri.EscapeDataString(link.PwdId)
            + "&stoken=" + Uri.EscapeDataString(stoken)
            + "&ver=2&pr=ucpro";
        var detailHeaders = new Dictionary<string, string>
        {
            ["origin"] = Origin,
            ["referer"] = Origin + "/",
            ["accept"] = "application/json, text/plain, */*",
        };
        HttpResult detailResp = await FetchAsync(HttpMethod.Get, detailUrl, null, null, detailHeaders, token)
            .ConfigureAwait(false);
        if (detailResp.StatusCode == 0)
        {
            return Result(ShareProbeState.Uncertain, detailResp.Error);
        }
        if (detailResp.Content.Length == 0)
        {
            return Result(ShareProbeState.Uncertain, "详情请求失败");
        }
        if (!TryParseJson(detailResp.Content, out JObject detail))
        {
            return Result(ShareProbeState.Uncertain, "响应解析失败");
        }

        int detailCode = ValueInt(detail["code"]);
        if (detailCode != 0)
        {
            string detailMsg = Coalesce(ValueStr(detail["message"]), "无法确认链接状态");
            if (ContainsAny(detailMsg, "提取码", "密码", "passcode"))
            {
                return Result(ShareProbeState.Locked, detailMsg);
            }
            if (ContainsAny(detailMsg, "不存在", "失效", "违规", "过期", "取消"))
            {
                return Result(ShareProbeState.Bad, detailMsg);
            }
            return Result(ShareProbeState.Uncertain, detailMsg);
        }

        JArray list = detail["data"]?["list"] as JArray;
        int shareStatus = ValueInt(detail["data"]?["share"]?["status"]);
        bool partialViolation = (bool?)detail["data"]?["share"]?["partial_violation"] ?? false;
        bool isExpire = (bool?)detail["data"]?["is_expire"] ?? false;

        if (list == null || list.Count == 0)
        {
            if (shareStatus > 1 && partialViolation)
            {
                return Result(ShareProbeState.Bad, $"分享链接部分违规已失效(share_status={shareStatus})");
            }
            if (shareStatus > 1)
            {
                return Result(ShareProbeState.Bad, $"分享链接已失效(share_status={shareStatus})");
            }
            if (isExpire)
            {
                return Result(ShareProbeState.Bad, "分享链接已过期");
            }
            return Result(ShareProbeState.Bad, "分享链接无效：文件列表为空");
        }

        if (shareStatus == 1 && partialViolation)
        {
            return Result(ShareProbeState.Ok, "链接有效但部分文件违规");
        }
        if (shareStatus == 1)
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }
        if (shareStatus == 3 && partialViolation)
        {
            return Result(ShareProbeState.Bad, "分享链接因违规已失效(share_status=3, partial_violation=true)");
        }
        if (shareStatus == 3)
        {
            return Result(ShareProbeState.Ok, "链接有效");
        }
        if (shareStatus > 1)
        {
            return Result(ShareProbeState.Bad, $"分享链接已失效(share_status={shareStatus})");
        }
        return partialViolation
            ? Result(ShareProbeState.Ok, "链接有效但部分文件违规")
            : Result(ShareProbeState.Ok, "链接有效");
    }

    private static ShareProbeResult Result(ShareProbeState state, string summary)
        => new ShareProbeResult { State = state, Summary = summary };
}