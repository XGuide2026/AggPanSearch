-- ----------------------------
-- 邀请搜索查询记录表（pan_invitesearch）
-- 说明：前台"查询下级"页每次调用 tg.bd.cn 团队名单接口都会写入一条记录。
--       主键为雪花 ID，由程序生成（entity.Create()），建表无需自增。
--       DataJson 存接口返回的 data 对象整体 JSON（含 count / data 成员数组 / zx_count / is_all_invite）。
-- 执行：在 MySQL 8.x 的目标库（本项目默认为 pansearch）里执行本脚本即可，可重复执行（IF NOT EXISTS）。
-- ----------------------------
CREATE TABLE IF NOT EXISTS `pan_invitesearch` (
  `Id` bigint NOT NULL COMMENT '主键(雪花ID)',
  `Keywords` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '查询手机号（关键字）',
  `Ip` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '查询来源IP',
  `IsInvite` tinyint(1) NULL DEFAULT 0 COMMENT '是否邀请：接口返回 data.count>=1 为 1，否则 0',
  `MemberCount` int NULL DEFAULT 0 COMMENT '成员数量（接口返回 data.count）',
  `Msg` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '接口返回 Msg 字段',
  `DataJson` text CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL COMMENT '接口返回的 data 对象整体 JSON',
  `CreateTime` datetime NULL DEFAULT NULL COMMENT '查询时间',
  PRIMARY KEY (`Id`) USING BTREE,
  INDEX `idx_create_time`(`CreateTime` ASC) USING BTREE,
  INDEX `idx_keywords`(`Keywords`(32) ASC) USING BTREE,
  INDEX `idx_ip`(`Ip`(32) ASC) USING BTREE,
  INDEX `idx_is_invite`(`IsInvite` ASC) USING BTREE
) ENGINE = InnoDB CHARACTER SET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci COMMENT = '邀请搜索查询记录表' ROW_FORMAT = Dynamic;