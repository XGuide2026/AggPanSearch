-- ----------------------------
-- 短链接转换 后台菜单（sysmenu）＋ 授权（sysmenuauthorize）
-- 说明：模式管理(模式选择)只对一级菜单名称过滤，新增一级目录「短链接」默认在管理模式显示。
-- 执行：本脚本在 MySQL 8.x 目标库执行即可。菜单 Id 采用较大的固定雪花风格 ID，避免与现有数据冲突；
--       若你希望用雪花算法生成新 Id，可删除此处固定 Id 改为在后台「系统管理-菜单管理」里手动新增。
-- 权限码规范：shorturl:shorturl:view/search/add/edit/delete，
--       控制器 ShortUrlController 的 AuthorizeFilter 与之对应。
-- 授权：默认授予「管理员」角色（sysrole Id=16508640061130146，AuthorizeType=1 角色）。
--       IsSystem=1 的系统用户（超级管理员）不看授权表即可见全部菜单，因此无需另行授权。
-- ----------------------------

-- 1. 一级目录「短链接」
INSERT INTO `sysmenu` (`Id`, `BaseIsDelete`, `BaseCreateTime`, `BaseModifyTime`, `BaseCreatorId`, `BaseModifierId`, `BaseVersion`, `ParentId`, `MenuName`, `MenuIcon`, `MenuUrl`, `MenuTarget`, `MenuSort`, `MenuType`, `MenuStatus`, `Authorize`, `Remark`) VALUES
(1755000000000000100, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 0, '短链接', 'fa fa-link', '', '', 85, 1, 1, '', '');

-- 2. 二级页面「短链转换」（管理模式显示在「短链接」目录下）
INSERT INTO `sysmenu` (`Id`, `BaseIsDelete`, `BaseCreateTime`, `BaseModifyTime`, `BaseCreatorId`, `BaseModifierId`, `BaseVersion`, `ParentId`, `MenuName`, `MenuIcon`, `MenuUrl`, `MenuTarget`, `MenuSort`, `MenuType`, `MenuStatus`, `Authorize`, `Remark`) VALUES
(1755000000000000101, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 1755000000000000100, '短链转换', '', 'ShortUrl/ShortUrl/ShortUrlIndex', '', 1, 2, 1, 'shorturl:shorturl:view', '');

-- 3. 按钮权限（页面内操作按钮，不显示在菜单树）
INSERT INTO `sysmenu` (`Id`, `BaseIsDelete`, `BaseCreateTime`, `BaseModifyTime`, `BaseCreatorId`, `BaseModifierId`, `BaseVersion`, `ParentId`, `MenuName`, `MenuIcon`, `MenuUrl`, `MenuTarget`, `MenuSort`, `MenuType`, `MenuStatus`, `Authorize`, `Remark`) VALUES
(1755000000000000102, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 1755000000000000101, '搜索', '', '', '', 2, 3, 1, 'shorturl:shorturl:search', ''),
(1755000000000000103, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 1755000000000000101, '新增', '', '', '', 3, 3, 1, 'shorturl:shorturl:add', ''),
(1755000000000000104, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 1755000000000000101, '修改', '', '', '', 4, 3, 1, 'shorturl:shorturl:edit', ''),
(1755000000000000105, 0, NOW(), NOW(), 16508640061130151, 16508640061130151, 0, 1755000000000000101, '删除', '', '', '', 5, 3, 1, 'shorturl:shorturl:delete', '');

-- 4. 授权：授予「管理员」角色（AuthorizeType=1=角色，AuthorizeId=16508640061130146）
INSERT INTO `sysmenuauthorize` (`Id`, `BaseCreateTime`, `BaseCreatorId`, `MenuId`, `AuthorizeId`, `AuthorizeType`) VALUES
(1755000000000000200, NOW(), 16508640061130151, 1755000000000000100, 16508640061130146, 1),
(1755000000000000201, NOW(), 16508640061130151, 1755000000000000101, 16508640061130146, 1),
(1755000000000000202, NOW(), 16508640061130151, 1755000000000000102, 16508640061130146, 1),
(1755000000000000203, NOW(), 16508640061130151, 1755000000000000103, 16508640061130146, 1),
(1755000000000000204, NOW(), 16508640061130151, 1755000000000000104, 16508640061130146, 1),
(1755000000000000205, NOW(), 16508640061130151, 1755000000000000105, 16508640061130146, 1);