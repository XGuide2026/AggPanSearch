-- ----------------------------
-- 短链接「数据统计」后台菜单（sysmenu）＋ 授权（sysmenuauthorize）
-- 说明：挂在「短链接」目录（Id=1755000000000000100）下，与「短链转换」并列。
-- 执行：本脚本在 MySQL 8.x 目标库执行即可（需先执行 pan_shorturl_menu.sql）。
-- 权限码规范：shorturl:shorturlstat:view / shorturl:shorturlstat:search，
--       控制器 ShortUrlStatController 的 AuthorizeFilter 与之对应。
-- 授权：默认授予「管理员」角色（sysrole Id=16508640061130146，AuthorizeType=1 角色）。
--       IsSystem=1 的系统用户（超级管理员）不看授权表即可见全部菜单，因此无需另行授权。
-- ----------------------------

-- 1. 二级页面「数据统计」（管理模式显示在「短链接」目录下，排在「短链转换」之后）
INSERT INTO `sysmenu` (`Id`, `BaseIsDelete`, `BaseCreateTime`, `BaseModifyTime`, `BaseCreatorId`, `BaseModifierId`, `BaseVersion`, `ParentId`, `MenuName`, `MenuIcon`, `MenuUrl`, `MenuTarget`, `MenuSort`, `MenuType`, `MenuStatus`, `Authorize`, `Remark`) VALUES
(1755000000000000110, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 1755000000000000100, '数据统计', '', 'ShortUrl/ShortUrlStat/ShortUrlStatIndex', '', 2, 2, 1, 'shorturl:shorturlstat:view', '');

-- 2. 按钮权限（页面内搜索，不显示在菜单树）
INSERT INTO `sysmenu` (`Id`, `BaseIsDelete`, `BaseCreateTime`, `BaseModifyTime`, `BaseCreatorId`, `BaseModifierId`, `BaseVersion`, `ParentId`, `MenuName`, `MenuIcon`, `MenuUrl`, `MenuTarget`, `MenuSort`, `MenuType`, `MenuStatus`, `Authorize`, `Remark`) VALUES
(1755000000000000111, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 1755000000000000110, '搜索', '', '', '', 1, 3, 1, 'shorturl:shorturlstat:search', '');

-- 3. 授权：授予「管理员」角色（AuthorizeType=1=角色，AuthorizeId=16508640061130146）
INSERT INTO `sysmenuauthorize` (`Id`, `BaseCreateTime`, `BaseCreatorId`, `MenuId`, `AuthorizeId`, `AuthorizeType`) VALUES
(1755000000000000210, NOW(), 16508640061130151, 1755000000000000110, 16508640061130146, 1),
(1755000000000000211, NOW(), 16508640061130151, 1755000000000000111, 16508640061130146, 1);
