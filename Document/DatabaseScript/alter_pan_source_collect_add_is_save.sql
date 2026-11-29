-- =============================================================================
-- pan_source_collect.IsSave 转存状态字段 建表脚本（MySQL / pansearch 库）
-- -----------------------------------------------------------------------------
-- 背景：将「是否已转存」从运行时动态判定（每次列表查询回表 pan_source 匹配）
--       改为数据库持久化字段 IsSave：
--         0   未转存（默认）
--         1   已转存（转存并分享成功）
--         -2  转存分享失败
-- 归属表：
--       pan_source_collect（采集资源表）：转存 Runner 按处理结果回写该字段
-- 幂等：字段存在则跳过新增；回填与兜底语句可重复执行；可安全重复运行。
-- =============================================================================

SET @db  := DATABASE();
SET @tbl := 'pan_source_collect';

-- =============================================================================
-- 1) 采集资源表 pan_source_collect 增加 IsSave 字段
--    int NOT NULL DEFAULT 0：默认未转存；1 已转存；-2 转存分享失败
-- =============================================================================
SET @sql := IF(
    (SELECT COUNT(*) FROM information_schema.COLUMNS
      WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @tbl AND COLUMN_NAME = 'IsSave') = 0,
    'ALTER TABLE `pan_source_collect`
     ADD COLUMN `IsSave` int NOT NULL DEFAULT 0
     COMMENT ''转存状态：0 未转存 1 已转存 -2 转存分享失败''',
    'SELECT ''pan_source_collect.IsSave already exists, skipped''');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- =============================================================================
-- 2) 回填历史已转存记录：本地资源表 pan_source 的 OriginalUrl（转存原链接，
--    即采集表 ResourceUrl 原文）命中本表 ResourceUrl 且未软删除 → 置 1。
--    必须确认 IsSave 列已存在后才执行，避免新增被跳过时该 UPDATE 报错。
-- =============================================================================
SET @sql := IF(
    (SELECT COUNT(*) FROM information_schema.COLUMNS
      WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @tbl AND COLUMN_NAME = 'IsSave') > 0,
    'UPDATE pan_source_collect pc
     INNER JOIN pan_source p
             ON p.OriginalUrl = pc.ResourceUrl
            AND (p.IsDelete IS NULL OR p.IsDelete != 1)
     SET pc.IsSave = 1
     WHERE pc.IsSave IS NULL OR pc.IsSave != 1',
    'SELECT ''pan_source_collect.IsSave missing, backfill skipped''');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;

-- =============================================================================
-- 3) 兜底：将残存的 NULL 归为未转存（0），与 NOT NULL DEFAULT 0 对齐
-- =============================================================================
UPDATE pan_source_collect SET IsSave = IFNULL(IsSave, 0) WHERE IsSave IS NULL;

-- =============================================================================
-- 4) 校验：确认字段定义与各状态分布
-- =============================================================================
SELECT TABLE_NAME, COLUMN_NAME, COLUMN_TYPE, COLUMN_DEFAULT, COLUMN_COMMENT
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = @db AND TABLE_NAME = @tbl AND COLUMN_NAME = 'IsSave';

SELECT IsSave, COUNT(*) AS cnt
FROM pan_source_collect
GROUP BY IsSave
ORDER BY IsSave;