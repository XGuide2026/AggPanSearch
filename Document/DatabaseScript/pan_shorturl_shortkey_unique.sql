-- ----------------------------
-- 短链接转换表（pan_shorturl）存量库升级脚本：短链接码唯一约束
-- 适用：已执行过旧版 pan_shorturl.sql（ShortKey 为普通索引 idx_short_key）的环境。
-- 背景：短链接码即原网盘链接的 share 标识（如 967781a4d102），同一 share 标识禁止重复添加，
--       一条短码精确对应一条记录，浏览统计按该短码（=按记录）归因；数据库层必须有唯一索引兜底。
-- 执行顺序：
--   1. 先确认无重复短码（重复会导致 ADD UNIQUE INDEX 失败 1062）：
--        SELECT ShortKey, COUNT(1) AS Cnt FROM pan_shorturl GROUP BY ShortKey HAVING Cnt > 1;
--      若有结果，按业务需要先删除/修正重复记录（同一条记录只保留一行）。
--   2. 再执行本脚本。
-- 说明：MySQL 8 不支持 DROP INDEX IF EXISTS / ADD INDEX IF NOT EXISTS；
--       重复执行会报 1091（索引不存在）或 1061（索引已存在），属正常，忽略即可。
-- ----------------------------
ALTER TABLE `pan_shorturl`
  DROP INDEX `idx_short_key`,
  ADD UNIQUE INDEX `uk_short_key`(`ShortKey` ASC) USING BTREE;
