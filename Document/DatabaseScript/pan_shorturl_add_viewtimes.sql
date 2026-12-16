-- ----------------------------
-- 短链接转换表（pan_shorturl）升级脚本：增加浏览次数 ViewTimes
-- 适用：已执行过 pan_shorturl.sql 建表、本身没有 ViewTimes 列的环境
-- 说明：MySQL 8 不支持 ADD COLUMN IF NOT EXISTS；
--       若已执行过本脚本，再次执行会报错 1060（Duplicate column name），属正常，可忽略。
-- 执行：在目标库（本面板默认 pansearch）里执行一次即可。
-- ----------------------------
ALTER TABLE `pan_shorturl`
  ADD COLUMN `ViewTimes` int NOT NULL DEFAULT 0 COMMENT '浏览次数' AFTER `FileCount`;