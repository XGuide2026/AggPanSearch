-- ----------------------------
-- 短链接模块建表脚本：pan_shorturl（转换表） + pan_shorturl_viewstat（每日浏览统计表）
-- 主键均为程序生成的雪花 ID（entity.Create()），建表无需自增。
-- 执行：MySQL 8.x 目标库（默认 pansearch）执行一次，可重复执行（IF NOT EXISTS）。
-- ----------------------------

-- 1. 短链接转换表 ----------------------------------------
-- 短码 = 原网盘链接的 share 标识（https://pan.quark.cn/s/967781a4d102 → 967781a4d102），
-- 同一 share 标识只允许一条记录（uk_short_key 唯一索引兜底）；
-- 短链接为裸域名格式（如 52pansou.com/quark/967781a4d102），不含 http/https 协议。
CREATE TABLE IF NOT EXISTS `pan_shorturl` (
  `Id` bigint NOT NULL COMMENT '主键(雪花ID)',
  `ResourceName` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL DEFAULT '' COMMENT '资源名称',
  `NetdiskUrl` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '原网盘链接（可含 #/list/share 尾缀）',
  `ShortKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL DEFAULT '' COMMENT '短链接码（=原链接 share 标识，创建后不再变化）',
  `ShortUrl` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '完整短链接（裸域名，如 52pansou.com/quark/967781a4d102）',
  `JumpMode` tinyint(1) NOT NULL DEFAULT 1 COMMENT '跳转模式：0=中转页跳转（显示中转页后自动跳转原链接） 1=自动跳转（不经过中转页直接跳转原链接） 2=推特短链接跳转（PC 端访问进中转页，移动端/未知客户端访问进推特跳转中转页）',
  `FileCount` int NOT NULL DEFAULT 0 COMMENT '资源文件个数',
  `FileSize` int NULL DEFAULT NULL COMMENT '资源大小：单位 M（1024 进制，如 6.2G 存为 6349），NULL 表示未填写',
  `ViewTimes` int NOT NULL DEFAULT 0 COMMENT '浏览次数',
  `CreateTime` datetime NULL DEFAULT NULL COMMENT '创建时间',
  PRIMARY KEY (`Id`) USING BTREE,
  UNIQUE INDEX `uk_short_key`(`ShortKey` ASC) USING BTREE,
  INDEX `idx_create_time`(`CreateTime` ASC) USING BTREE,
  INDEX `idx_netdisk_url`(`NetdiskUrl`(191) ASC) USING BTREE
) ENGINE = InnoDB CHARACTER SET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci COMMENT = '短链接转换表' ROW_FORMAT = Dynamic;

-- 2. 短链接每日浏览统计表 --------------------------------
-- 同一短链（ShortUrlId）同一天（StatDate）唯一一行（uk_shorturl_date 唯一索引兜底），
-- 按客户端类型分别累计：MobileCount=移动端，DesktopCount=电脑端，UnknownCount=未知客户端；
-- 合计不落库，查询时由三类求和。统计页按 ShortKey 聚合，展开行按 ShortKey 查每日明细。
-- 计数口径与 pan_shorturl.ViewTimes 一致（同一 IP 同一短链 1 小时内重复点击只计一次）。
CREATE TABLE IF NOT EXISTS `pan_shorturl_viewstat` (
  `Id` bigint NOT NULL COMMENT '主键(雪花ID)',
  `ShortUrlId` bigint NOT NULL COMMENT '短链接转换记录 Id（pan_shorturl.Id）',
  `ShortKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL DEFAULT '' COMMENT '短链接码（=原链接 share 标识，冗余便于按短码聚合）',
  `ResourceName` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL DEFAULT '' COMMENT '资源名称（冗余快照，短链删除后仍可展示）',
  `StatDate` date NOT NULL COMMENT '统计日期',
  `MobileCount` int NOT NULL DEFAULT 0 COMMENT '移动端浏览数量',
  `DesktopCount` int NOT NULL DEFAULT 0 COMMENT '电脑端浏览数量',
  `UnknownCount` int NOT NULL DEFAULT 0 COMMENT '未知客户端浏览数量',
  `CreateTime` datetime NULL DEFAULT NULL COMMENT '创建时间',
  `ModifyTime` datetime NULL DEFAULT NULL COMMENT '最后更新时间',
  PRIMARY KEY (`Id`) USING BTREE,
  UNIQUE INDEX `uk_shorturl_date`(`ShortUrlId` ASC, `StatDate` ASC) USING BTREE,
  INDEX `idx_stat_date`(`StatDate` ASC) USING BTREE,
  INDEX `idx_short_key`(`ShortKey` ASC) USING BTREE
) ENGINE = InnoDB CHARACTER SET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci COMMENT = '短链接每日浏览统计表' ROW_FORMAT = Dynamic;
