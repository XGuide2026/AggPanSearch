-- ----------------------------
-- 短链接模块数据重置脚本（短码改为 share 标识后的一次性清理）
-- 背景：旧版短码为「每条转换记录随机生成 8 位 base36」，与新规则（短码 = 原链接 share 标识，
--       如 https://pan.quark.cn/s/967781a4d102 → 短码 967781a4d102）语义不一致，
--       历史记录无法复用，直接清空后重新添加即可。
-- 执行顺序：先清每日统计（子表），再清转换记录（主表），避免统计页残留孤儿数据。
-- 注意：TRUNCATE 不可回滚且会重置自增，执行前请自行备份；无 DROP 权限时改用文件末尾的 DELETE 版本。
-- 表结构无需变更：pan_shorturl 的 UNIQUE uk_short_key(ShortKey) 在新规则下仍是必需的兜底约束
--       （同一 share 标识禁止重复添加）。
-- ----------------------------

TRUNCATE TABLE `pan_shorturl_viewstat`;
TRUNCATE TABLE `pan_shorturl`;

-- 唯一索引校验：应返回 uk_short_key 一行；无结果说明存量库仍是普通索引，执行文件末尾的 ALTER 补建
SHOW INDEX FROM `pan_shorturl` WHERE Key_name = 'uk_short_key';

-- 清空校验：两条均应返回 0
SELECT COUNT(1) AS shorturl_cnt FROM `pan_shorturl`;
SELECT COUNT(1) AS viewstat_cnt FROM `pan_shorturl_viewstat`;

-- 若 SHOW INDEX 无结果，补建唯一索引（重复执行会报 1091/1061，属正常）：
-- ALTER TABLE `pan_shorturl`
--   DROP INDEX `idx_short_key`,
--   ADD UNIQUE INDEX `uk_short_key`(`ShortKey` ASC) USING BTREE;

-- 无 TRUNCATE 权限时的替代写法（按顺序执行）：
-- DELETE FROM `pan_shorturl_viewstat`;
-- DELETE FROM `pan_shorturl`;
