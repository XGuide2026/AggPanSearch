-- --------------------------------------------------------
-- 表：pan_source_share
-- 说明：前台用户"一键转存并分享"生成的分享记录
--       （用户使用自己上传的网盘Cookie，把本站"本地资源"转存到自己的网盘，
--        转存一个分享一个，生成的分享链接与资源信息落库到本表）
-- 字段：全部来自 pan_source（本地资源表），另外新增：
--       Mobile（手机号，用户标识，与 pan_invitecookie.Mobile 语义一致）
--       PanInviteExportId（网盘CookieID，即 pan_invitecookie 的主键）
-- 备注：判重依据 = PanInviteExportId + OriginalUrl（同一用户转存过同一原始链接则跳过）
-- 备注：Url 列为转存后生成的新分享链接；OriginalUrl 列为转存前的原始分享链接
-- --------------------------------------------------------
CREATE TABLE IF NOT EXISTS `pan_source_share` (
  `Id` bigint NOT NULL COMMENT '主键(雪花ID)',
  `Title` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL COMMENT '资源名称',
  `Url` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL COMMENT '资源地址（转存成功后生成的新分享链接）',
  `Content` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL COMMENT '内容',
  `PageViews` int NOT NULL DEFAULT 0 COMMENT '浏览量',
  `IsTime` int NOT NULL DEFAULT 0 COMMENT '0正常 1临时文件',
  `IsUser` tinyint NOT NULL DEFAULT 0 COMMENT '状态 0=后台添加 1=用户添加',
  `Fid` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL DEFAULT NULL COMMENT '夸克标识',
  `IsType` int NOT NULL DEFAULT 0 COMMENT '0夸克网盘 1阿里网盘 2百度网盘 3UC网盘 4迅雷网盘',
  `Sort` int NOT NULL DEFAULT 0 COMMENT '排序',
  `IsTop` tinyint NOT NULL DEFAULT 0 COMMENT '是否置顶 0=否 1=是',
  `Code` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL DEFAULT NULL COMMENT '提取码',
  `SourceCategoryId` int NOT NULL DEFAULT 0 COMMENT '分类ID',
  `VodContent` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL DEFAULT '' COMMENT '资源介绍',
  `VodPic` text CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NOT NULL COMMENT '资源图片',
  `Status` tinyint NOT NULL DEFAULT 1 COMMENT '状态 0=禁用 1=启用',
  `IsDelete` tinyint NOT NULL DEFAULT 0 COMMENT '是否删除 0=正常 1=软删除',
  `BaseCreateTime` datetime NULL DEFAULT NULL COMMENT '创建时间',
  `BaseCreatorId` bigint NULL DEFAULT NULL COMMENT '创建人ID',
  `BaseModifyTime` datetime NULL DEFAULT NULL COMMENT '修改时间',
  `BaseModifierId` bigint NULL DEFAULT NULL COMMENT '修改人ID',
  `BaseVersion` int NULL DEFAULT NULL COMMENT '数据版本号(每次更新+1)',
  `FileCount` int NULL DEFAULT NULL COMMENT '文件个数',
  `FileSize` int NULL DEFAULT NULL COMMENT '文件大小（单位 M）',
  `ShareValidityPeriod` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_general_ci NULL DEFAULT NULL COMMENT '资源有效期',
  `OriginalUrl` text CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL COMMENT '转存原链接（判重依据之一）',
  `Mobile` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '手机号（用户标识，与 pan_invitecookie.Mobile 一致）',
  `PanInviteExportId` bigint NULL DEFAULT NULL COMMENT '网盘CookieID（pan_invitecookie 主键）',
  PRIMARY KEY (`Id`) USING BTREE,
  INDEX `idx_mobile`(`Mobile`(11) ASC) USING BTREE,
  INDEX `idx_pan_invitecookie_id`(`PanInviteExportId` ASC) USING BTREE,
  INDEX `idx_original_url`(`OriginalUrl`(191) ASC) USING BTREE,
  INDEX `idx_create_time`(`BaseCreateTime` ASC) USING BTREE
) ENGINE = InnoDB CHARACTER SET = utf8mb4 COLLATE = utf8mb4_general_ci COMMENT = '前台用户转存并分享记录表' ROW_FORMAT = Dynamic;