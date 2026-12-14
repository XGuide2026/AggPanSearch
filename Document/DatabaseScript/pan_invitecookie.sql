-- --------------------------------------------------------
-- 表：pan_invitecookie
-- 说明：下级上传网盘Cookie（原表名 pan_inviteexport，2026-12-10 更名）
-- 字段：手机号（Mobile 列）、名称（Name 列）、网盘Cookie（加密存储）、网盘类型、
--       是否导出静态站点（IsExportSite）、导出静态站点时间（ExportSiteTime）、
--       是否导出资源表格（IsExportTable）、导出资源表格时间（ExportTableTime）、
--       来源IP、上传时间、检查分类结果、主键ID
-- 备注：Cookie 落库前经 AES 加密（Base64），表内不存明文
-- 备注：前台"上传网盘Cookie"已下线导出选项，两个导出标记固定为 0；网盘类型固定为夸克网盘
-- 备注：手机号取自"下级查询"页验证成功的下级手机号，作为该记录的用户标识（后台按手机号检索）
-- 备注：ExportSiteTime / ExportTableTime 在前台导出静态站点/导出资源表格成功后由程序回写
-- 备注：CheckCategoryMsg 记录前台"一键转存并分享"点击「检查分类」的执行结果
--       （检查时间 / 是否通过 / 根目录是否存在「采集资源」/ 该文件夹下的文件夹名称清单 / 缺失分类）
-- --------------------------------------------------------
CREATE TABLE IF NOT EXISTS `pan_invitecookie` (
  `Id` bigint NOT NULL COMMENT '主键(雪花ID)',
  `Mobile` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '手机号（下级标识）',
  `Name` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '名称（用户自定义标识，可为空）',
  `Cookie` text CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL COMMENT '网盘Cookie（AES加密后Base64存储）',
  `PanType` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '网盘类型',
  `IsExportSite` tinyint(1) NOT NULL DEFAULT 0 COMMENT '是否导出静态站点：1是 0否',
  `ExportSiteTime` datetime NULL DEFAULT NULL COMMENT '导出静态站点时间',
  `IsExportTable` tinyint(1) NOT NULL DEFAULT 0 COMMENT '是否导出资源表格：1是 0否',
  `ExportTableTime` datetime NULL DEFAULT NULL COMMENT '导出资源表格时间',
  `Ip` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '来源IP',
  `CheckCategoryMsg` text CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL COMMENT '「检查分类」执行结果（检查时间/是否通过/根目录是否存在「采集资源」/ 其下文件夹名称）',
  `CheckCategoryTime` datetime NULL DEFAULT NULL COMMENT '「检查分类」执行时间（最后一次点击「检查分类」的时间）',
  `CreateTime` datetime NULL DEFAULT NULL COMMENT '上传时间',
  PRIMARY KEY (`Id`) USING BTREE,
  INDEX `idx_mobile`(`Mobile`(11) ASC) USING BTREE,
  INDEX `idx_create_time`(`CreateTime` ASC) USING BTREE,
  INDEX `idx_ip`(`Ip`(32) ASC) USING BTREE
) ENGINE = InnoDB CHARACTER SET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci COMMENT = '下级上传网盘Cookie后的资源导出记录表' ROW_FORMAT = Dynamic;

-- --------------------------------------------------------
-- 升级脚本 1：旧表改名（已建过 pan_inviteexport 的库执行以下一句，改名后表内数据原样保留）
-- --------------------------------------------------------
RENAME TABLE `pan_inviteexport` TO `pan_invitecookie`;

-- --------------------------------------------------------
-- 升级脚本 2：新增「是否导出静态站点时间」「是否导出资源表格时间」字段
-- （已建过表 / 上一步刚改名过来的库，字段不存在时执行；重复执行会报列已存在，可先确认）
-- --------------------------------------------------------
ALTER TABLE `pan_invitecookie` ADD COLUMN `ExportSiteTime` datetime NULL DEFAULT NULL COMMENT '导出静态站点时间' AFTER `IsExportSite`;
ALTER TABLE `pan_invitecookie` ADD COLUMN `ExportTableTime` datetime NULL DEFAULT NULL COMMENT '导出资源表格时间' AFTER `IsExportTable`;