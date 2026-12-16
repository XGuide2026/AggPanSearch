-- ----------------------------
-- 短链接转换表（pan_shorturl）数据统一脚本：去掉短链接的 http/https 协议前缀
-- 适用：已执行过 pan_shorturl.sql、历史短链接字段存的是带协议地址（如 https://52pansou.com/quark/xxx）的环境
-- 说明：新版生成规则为裸域名（如 52pansou.com/quark/xxx），历史数据可用本脚本一次性统一；
--       只剥离首个 "://" 前缀及其后保留内容，无协议的记录不会被匹配，可重复执行。
-- 执行：在目标库（本面板默认 pansearch）里执行一次即可。
-- ----------------------------
UPDATE `pan_shorturl`
SET `ShortUrl` = SUBSTRING(`ShortUrl`, INSTR(`ShortUrl`, '://') + 3)
WHERE `ShortUrl` LIKE '%://%';
