-- ----------------------------
-- 短链接转换表（pan_shorturl）升级脚本：资源大小 ResourceSize(展示文本) → FileSize(单位 M)
-- 适用：已执行过 pan_shorturl.sql 建表、资源大小仍为 ResourceSize varchar 列的环境
-- 说明：与资源采集表 pan_source.FileSize 保持同口径（int，单位 M，按 1024 进制换算，如 6.2G 存为 6349）。
--       执行顺序：先加列 → 把存量展示文本（如 6.2GB / 512MB）换算为 M → 删旧列。
--       MySQL 8 不支持 ADD COLUMN IF NOT EXISTS / DROP COLUMN IF EXISTS；
--       若已执行过本脚本，再次执行会报错 1060（Duplicate column name）或 1091（Can't DROP），属正常，可忽略。
-- 执行：在目标库（本面板默认 pansearch）里执行一次即可。
-- ----------------------------
ALTER TABLE `pan_shorturl`
  ADD COLUMN `FileSize` int NULL DEFAULT NULL COMMENT '资源大小：单位 M（与采集表 FileSize 同口径，按 1024 进制换算，如 6.2G 存为 6349），NULL 表示未填写' AFTER `FileCount`;

-- 存量文本转 M：仅处理「数字 + 可选空格 + GB/G/MB/M」的纯大小文本，
-- 用 REGEXP 先过滤脏数据，避免 MySQL 8 严格模式下 CAST 非法文本报 1292 截断错误。
UPDATE `pan_shorturl`
   SET `FileSize` = CASE
         WHEN UPPER(TRIM(`ResourceSize`)) REGEXP '^[0-9]+([.][0-9]+)?[ ]?GB$'
              THEN ROUND(CAST(REPLACE(UPPER(TRIM(`ResourceSize`)), 'GB', '') AS DECIMAL(18, 2)) * 1024)
         WHEN UPPER(TRIM(`ResourceSize`)) REGEXP '^[0-9]+([.][0-9]+)?[ ]?G$'
              THEN ROUND(CAST(REPLACE(UPPER(TRIM(`ResourceSize`)), 'G', '') AS DECIMAL(18, 2)) * 1024)
         WHEN UPPER(TRIM(`ResourceSize`)) REGEXP '^[0-9]+([.][0-9]+)?[ ]?MB$'
              THEN ROUND(CAST(REPLACE(UPPER(TRIM(`ResourceSize`)), 'MB', '') AS DECIMAL(18, 2)))
         WHEN UPPER(TRIM(`ResourceSize`)) REGEXP '^[0-9]+([.][0-9]+)?[ ]?M$'
              THEN ROUND(CAST(REPLACE(UPPER(TRIM(`ResourceSize`)), 'M', '') AS DECIMAL(18, 2)))
         ELSE NULL
       END
 WHERE `ResourceSize` IS NOT NULL
   AND TRIM(`ResourceSize`) <> '';

-- 删除旧的展示文本列（数据已换算到 FileSize，无法识别的文本不再保留）
ALTER TABLE `pan_shorturl`
  DROP COLUMN `ResourceSize`;
