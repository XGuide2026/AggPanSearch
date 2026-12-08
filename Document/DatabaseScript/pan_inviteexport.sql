-- --------------------------------------------------------
-- 表：pan_inviteexport
-- 说明：下级上传网盘Cookie后的资源导出记录
-- 字段：手机号（Mobile 列）、名称（Name 列）、网盘Cookie（加密存储）、网盘类型、是否导出静态站点、是否导出资源表格、来源IP、上传时间、检查分类结果、主键ID
-- 备注：Cookie 落库前经 AES 加密（Base64），表内不存明文
-- 备注：前台"上传网盘Cookie"已下线导出选项，两个导出标记固定为 0；网盘类型固定为夸克网盘
-- 备注：手机号取自"下级查询"页验证成功的下级手机号，作为该记录的用户标识（后台按手机号检索）
-- 备注：CheckCategoryMsg 记录前台"一键转存并分享"点击「检查分类」的执行结果
--       （检查时间 / 是否通过 / 根目录是否存在「采集资源」/ 该文件夹下的文件夹名称清单 / 缺失分类）
-- --------------------------------------------------------
CREATE TABLE IF NOT EXISTS `pan_inviteexport` (
  `Id` bigint NOT NULL COMMENT '主键(雪花ID)',
  `Mobile` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '手机号（下级标识）',
  `Name` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '名称（用户自定义标识，可为空）',
  `Cookie` text CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL COMMENT '网盘Cookie（AES加密后Base64存储）',
  `PanType` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '网盘类型',
  `IsExportSite` tinyint(1) NOT NULL DEFAULT 0 COMMENT '是否导出静态站点：1是 0否',
  `IsExportTable` tinyint(1) NOT NULL DEFAULT 0 COMMENT '是否导出资源表格：1是 0否',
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
-- 升级脚本：已建过旧版表（Mobile 存名称、无 Name 列）的库执行下面这句即可
-- 旧数据的 Mobile 为名称，可按需手工回填手机号，再把名称挪到 Name 列
-- --------------------------------------------------------
-- ALTER TABLE `pan_inviteexport` ADD COLUMN `Name` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '名称（用户自定义标识，可为空）' AFTER `Mobile`;

-- --------------------------------------------------------
-- 升级脚本：新增「检查分类结果」字段（已建过表的库执行下面这句即可，可重复执行前先确认字段不存在）
-- --------------------------------------------------------
ALTER TABLE `pan_inviteexport` ADD COLUMN `CheckCategoryMsg` text CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL COMMENT '「检查分类」执行结果（检查时间/是否通过/根目录是否存在「采集资源」/ 其下文件夹名称）' AFTER `Ip`;

-- --------------------------------------------------------
-- 升级脚本：新增「检查分类时间」字段（已建过表的库执行下面这句即可）
-- --------------------------------------------------------
ALTER TABLE `pan_inviteexport` ADD COLUMN `CheckCategoryTime` datetime NULL DEFAULT NULL COMMENT '「检查分类」执行时间（最后一次点击「检查分类」的时间）' AFTER `CheckCategoryMsg`;
