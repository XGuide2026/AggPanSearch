<div align="center">

# AggPanSearch

📦 **网盘资源聚合搜索平台 · 夸克网盘资源整理与一键转存**

[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com/)
[![C#](https://img.shields.io/badge/language-C%23-512BD4.svg)]()
[![GitHub stars](https://img.shields.io/github/stars/XGuide2026/AggPanSearch?style=social)](https://github.com/XGuide2026/AggPanSearch)

</div>

AggPanSearch全称“AggregationPanSearch”, 是一个**网盘资源聚合搜索平台**+**网盘资源分类整理系统**。
搜索资源来源，以Telegram频道搜索核心（C# 版），并扩展了插件化全网搜索、并发调度、结果归并、网盘类型识别与二级缓存。
提供面向普通访客的网盘资源搜索+分类查看优质的夸克网盘资源。
除了支持最基本的网盘资源搜索，如有做网盘拉新、网盘资源采集的开发者，强烈推荐尝试一下，已有1000+优质夸克网盘资源、分类全面、图文并茂可直接使用，配置好的你夸克网盘Cookie即可一键转存并分享成自己的。

> 技术栈：.NET 10 / ASP.NET Core MVC + Razor /Bootstrap/ MySQL（兼容 SQLServer、Oracle）/ Memory 或 Redis 缓存 / Quartz 定时任务

![](https://files.mdnice.com/user/4562/b51ac166-7ac1-4a47-a507-643989aa4126.png)

---

## 快速体验

在线体验： [https://52pansou.com](https://52pansou.com)

后台提供1000+优质夸克网盘资源（存储空间刚好1T以内适合新用户），后台配置自己的夸克网盘Cookie,即可直接转存到自己的夸克网盘。

站点采集资源：

![](https://files.mdnice.com/user/4562/e6b3be6a-616e-4cc4-85c6-893411f5aa3f.png)

本地资源，分类查看：

![](https://files.mdnice.com/user/4562/007d9348-cfa6-4d6f-bc60-d2e1f9ef1310.png)

如有想参与夸克网盘（百度、UC、迅雷、光鸭）的，或者想提升网盘拉新收益的，可参考教程文档：

[《2026年最新：网盘拉新教程文档+资源合集+资源社群》](https://www.kdocs.cn/l/caABN0YkNNzz)

![](https://files.mdnice.com/user/4562/95225a91-fa24-4e70-a33b-ba4f0e1807bb.png)

教程目录：

* 1、如何开通推广权限
* 2、自媒体冷启动社群
* 3、我的收益
* 4、8个正确的推广案例（持续更新）
* 5、4个错误的推广案例（引以为戒）
* 6、网盘资源文档
* 7、相关问题
* 8、官方公告（闭坑的违禁推广资源）

## 功能总览

### 用户前台（面向访客）

- :mag: **全网资源搜索**：并发搜索100+个 Telegram 频道+搜索插件，并聚合结果，支持10种网盘类型筛选。
- :cloud: **支持10种网盘类型**：目前支持夸克网盘/百度网盘/阿里云盘/UC网盘/迅雷网盘/115云盘/123云盘/天翼网盘/移动云盘。
- :free: **访客可搜**：搜索不强制登录，不经过第三方转存，直链获取，简单方便。
- :link: **链接有效性检测**：可忽略无效链接，不浪费你的每一次点击。
- :open_file_folder: **资源分类浏览**：20+分类、1000+优质资源完全免费，分类包括影视剧集、AI学习类、两性相关、音乐歌曲、电子书、电脑游戏、赚钱副业、特殊资源、图库壁纸、古籍文献、辑摄影、教育资料、软件工具、风水玄学、手机游戏、学习教程、英语资料
- :bar_chart: **搜索统计**：展示今日搜索量、总搜索量、平均搜索耗时。

### 管理后台（网盘管理）

- :tv: **Telegram频道管理**：每个频道一条记录，可单独**启停 / 分组 / 排序**；**频道检测**（是否可访问 + 最近一次发布网盘资源的时间）；
- :package: **采集网盘资源**：从网盘资源站采集资源到本地资源，支持详情页 / 单个列表 / 分页列表三种模式，一键转存并分享到自己的夸克网盘。
- :open_file_folder: **本地资源管理**：前端分类显示采集的夸克网盘资源，适合做网盘拉新。**AI 改写资源介绍**、**自动生成资源封面图**。
- :label: **资源分类管理**：自定义分类，采集的资源将会自动归类到对应分类下，前台可按分类浏览。
- :scroll: **搜索日志**：关键词、来源 IP、是否缓存、结果数、各网盘结果分布、耗时；今日/总量统计与清空。
- :balance_scale: **版权投诉审核**：查看前台投诉（含证明材料），批量**通过 / 驳回**（必填备注）；审核通过后作品名自动写入版权关键词，前台搜索即时过滤。
- :art: **参数配置 / 主题**：全站 `pan_conf` 参数维护、开启各项设置、站点主题一键切换。



## 核心设计

### 搜索链路（全网搜索）

```
前台输入关键词
  └─ /api/other/web_search (UserFrontendApiController)
       ├─ 读取「搜索设置」（屏蔽词 / 搜索插件 / 网盘类型，60s 进程内缓存）
       ├─ 读取启用中的 TG 频道（pan_search_channel.status=1，60s 缓存）
       ├─ 屏蔽词预判（命中直接返回空，毫秒级）
       └─ AggPanSearchService.SearchAsync
            ├─ TgChannelSource：抓取各 TG 频道 t.me/s/{channel}?q={keyword}
            ├─ TgParser：解析标题/链接/密码/日期，跳过频道简介与无资源行
            ├─ 插件源：GenericJsonNetdiskPlugin 等第三方搜索接口
            ├─ SearchEngine：并发调度（上限 16，可配）、结果归并去重、按网盘类型分组
            └─ 二级缓存（进程内 Memory，可配 Redis），空结果不缓存
```



---

## 快速开始

1. 新建数据库并导入表结构（或使用项目自带 SQL 脚本）：

   ```sql
   CREATE DATABASE aggpansearch DEFAULT CHARACTER SET utf8mb4;
   ```

2. 修改连接串：`AggPanSearch.Web/AggPanSearch.Admin.Web/appsettings.json` 的 `SystemConfig:DBConnectionString`

   ```json
   "DBConnectionString": "server=localhost;database=aggpansearch;user=root;password=123456;port=3306;pooling=true;charset=utf8mb4;"
   ```
 
   - 线上环境可编辑 `appsettings.Production.json` 仅覆盖连接串（该文件已被 `.gitignore` 忽略，不提交敏感信息）

3. 启动两个 Web 项目：

   - `AggPanSearch.Admin.Web`：管理后台 + 用户前台，默认地址 `http://localhost:5000`
   - `AggPanSearch.Admin.WebApi`：独立 Api（WebApi 登录、跨站），默认地址 `http://localhost:5001`

4. 如需启用 TG 全网搜索，在 `AggPanSearch:Proxy` 填入代理地址（国内直连 t.me 通常不通，会导致 0 结果）：

   ```json
   "AggPanSearch": {
     "Proxy": "http://127.0.0.1:7890",
     "Concurrency": 0,
     "AsyncResponseTimeoutSeconds": 4.0,
     "CacheTtlMinutes": 60
   }
   ```

---

## 环境要求

- **运行时**：.NET 10 SDK（net10.0，LTS）
- **数据库**：MySQL 8.x（默认）；工程同时兼容 SQLServer / Oracle，通过 `SystemConfig:DBProvider` 切换
- **缓存**：默认进程内 Memory；如配置 `CacheProvider: Redis`，需另备 Redis 服务
- **截图**（可选，用于后台「自动截图」任务）：服务器需安装 Chromium，在发布目录执行：

  ```bash
  playwright install chromium
  ```

  > Playwright 版本固定 1.61.0（对应 Chromium 1228）；升级该包后必须重新执行 `playwright install chromium`，并确保服务器磁盘足够。
- **任务调度**：Quartz 在线定时任务，内置执行结果日志
- **网络（可选）**：TG 频道全网搜索需代理（见上），`AggPanSearch:Proxy` 支持 `http://` 或 `socks5://`

---

## 解决方案结构

```
AggPanSearch.sln
├─ AggPanSearch                # 核心搜索库（pansou C# 移植）
│   ├─ Sources/                #   TG 频道源、解析器、频道探测、插件源
│   ├─ Engine/                 #   搜索引擎：并发调度、归并去重、排序、缓存
│   ├─ Detection/              #   网盘类型识别、链接规范化、提取码抽取
│   ├─ Models/                 #   搜索请求/响应/结果模型
│   └─ Cache/                  #   二级缓存抽象
├─ AggPanSearch.Business       # 业务逻辑层（资源、频道、采集、分类、投诉、日志等）
├─ AggPanSearch.Data           # EF Core 数据访问（MySQL/SqlServer/Oracle）
├─ AggPanSearch.Entity         # 实体 / 枚举 / 模型
├─ AggPanSearch.Cache          # Redis / Memory 缓存实现
├─ AggPanSearch.Util           # 公共工具、代码生成、雪花 ID
├─ AggPanSearch.AI             # AI 能力（资源介绍改写等）
├─ AggPanSearch.CollectSite    # 资源站采集引擎
└─ AggPanSearch.Web
    ├─ AggPanSearch.Admin.Web  # 管理后台 + 用户前台（MVC/Razor）
    └─ AggPanSearch.Admin.WebApi
```

---

## License

[MIT](https://github.com/XGuide2026/AggPanSearch)