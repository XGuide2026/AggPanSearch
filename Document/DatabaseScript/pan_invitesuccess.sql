-- ----------------------------
-- 邀请成功成员表（pan_invitesuccess）
-- 说明：从 pan_invitesearch 记录中解析 datajson 的 data 数组，每个成员写一条明细。
--       字段构成 = pan_invitesearch 去除 MemberCount / Msg / DataJson 后的查询维度字段
--               + 团队成员字段（来自 datajson.data 数组元素，如 uid/level/name/phone 等）。
--       主键为雪花 ID，由程序生成（entity.Create()），建表无需自增。
-- 执行：在 MySQL 8.x 的目标库（本项目默认为 pansearch）里执行本脚本即可，可重复执行（IF NOT EXISTS）。
-- ----------------------------
CREATE TABLE IF NOT EXISTS `pan_invitesuccess` (
  `Id` bigint NOT NULL COMMENT '主键(雪花ID)',
  `Keywords` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '查询手机号（关键字，冗余自 pan_invitesearch）',
  `Ip` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '查询来源IP（冗余自 pan_invitesearch）',
  `IsInvite` tinyint(1) NULL DEFAULT 0 COMMENT '是否邀请：1=是，0=否（冗余自 pan_invitesearch）',
  `CreateTime` datetime NULL DEFAULT NULL COMMENT '查询时间（冗余自 pan_invitesearch）',
  `Uid` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '成员UID',
  `Level` varchar(8) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '成员等级（一级/二级）',
  `Name` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '成员昵称',
  `Phone` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '成员手机号',
  `HasNextTeam` varchar(4) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '是否有下级：1=有，0=无',
  `InvitedOpenVip` int NULL DEFAULT 0 COMMENT '是否开通会员：1=是，0=否',
  `Status` varchar(4) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NULL DEFAULT NULL COMMENT '成员状态',
  `MemberCreateTime` datetime NULL DEFAULT NULL COMMENT '成员注册时间（datajson.created_at，补全出生日期用）',
  `Money` int NULL DEFAULT 0 COMMENT '余额',
  `CyMoney` int NULL DEFAULT 0 COMMENT '提现金额',
  `CjNum` int NULL DEFAULT 0 COMMENT '出局次数',
  PRIMARY KEY (`Id`) USING BTREE,
  INDEX `idx_phone`(`Phone`(16) ASC) USING BTREE,
  INDEX `idx_uid`(`Uid`(32) ASC) USING BTREE,
  INDEX `idx_keywords`(`Keywords`(32) ASC) USING BTREE,
  INDEX `idx_create_time`(`CreateTime` ASC) USING BTREE,
  INDEX `idx_is_invite`(`IsInvite` ASC) USING BTREE
) ENGINE = InnoDB CHARACTER SET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci COMMENT = '邀请成功成员明细表' ROW_FORMAT = Dynamic;