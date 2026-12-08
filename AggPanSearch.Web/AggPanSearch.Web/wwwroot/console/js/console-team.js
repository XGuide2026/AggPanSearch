/*!
 * 前台拉新流程共享存储（/console/invite、/console/start 等页面共用）
 *
 * 用途：把"查询下级"页查询成功（命中下级）时的手机号与下级成员列表保存在浏览器本地，
 *       供流程后面的页面（如"新人快速冷启动"的 Cookie 上传 / 一键搭建静态资源站点）直接复用，
 *       用户无需重复输入手机号。
 *
 * 语义：**覆盖**——每次查询成功的下级用户都会覆盖上一次保存的内容，
 *      浏览器里始终只保留最近一次成功的查询结果，不做累积。
 */
(function (global) {
    'use strict';

    // 存储键（localStorage）。后续页面统一通过本模块读写，避免各处硬编码字符串不一致。
    var STORAGE_KEY = 'console_team_info';

    // 下级成员列表最多保留条数，防止异常数据撑爆 localStorage 配额
    var MAX_LIST_SIZE = 200;

    function hasStorage() {
        try {
            return !!global.localStorage;
        } catch (e) {
            // 隐私模式 / 禁用 Cookie 时访问 localStorage 可能直接抛异常
            return false;
        }
    }

    function readRaw() {
        if (!hasStorage()) { return null; }
        try {
            var raw = global.localStorage.getItem(STORAGE_KEY);
            if (!raw) { return null; }
            var data = JSON.parse(raw);
            return (data && typeof data === 'object') ? data : null;
        } catch (e) {
            return null;
        }
    }

    function writeRaw(data) {
        if (!hasStorage()) { return false; }
        try {
            global.localStorage.setItem(STORAGE_KEY, JSON.stringify(data));
            return true;
        } catch (e) {
            return false;
        }
    }

    var ConsoleTeam = {

        /** 存储键（供其它脚本直接清理时使用） */
        STORAGE_KEY: STORAGE_KEY,

        /**
         * 保存一次成功查询到的下级信息（**覆盖**上一次保存的内容）。
         * @param {string} mobile 查询的手机号
         * @param {Array}  list   下级成员列表
         * @param {Object} extra  附加信息（count/isInvite 等），可为空
         */
        save: function (mobile, list, extra) {
            mobile = (mobile || '').trim();
            if (!mobile) { return false; }

            var members = Array.isArray(list) ? list.slice(0, MAX_LIST_SIZE) : [];
            var data = {
                mobile: mobile,
                list: members,
                count: (extra && typeof extra.count === 'number') ? extra.count : members.length,
                isInvite: extra ? !!extra.isInvite : true,
                savedAt: new Date().toISOString()
            };
            return writeRaw(data);
        },

        /**
         * 读取最近一次成功查询保存的下级信息；没有则返回 null。
         */
        load: function () {
            var data = readRaw();
            if (!data || !data.mobile) { return null; }
            if (!Array.isArray(data.list)) { data.list = []; }
            return data;
        },

        /**
         * 只取手机号；没有保存过返回空串。
         */
        getMobile: function () {
            var data = ConsoleTeam.load();
            return data ? data.mobile : '';
        },

        /**
         * 只取下级成员列表；没有保存过返回空数组。
         */
        getMembers: function () {
            var data = ConsoleTeam.load();
            return data ? data.list : [];
        },

        /**
         * 清除保存的下级信息（用户主动退出 / 重置时使用）。
         */
        clear: function () {
            if (!hasStorage()) { return false; }
            try {
                global.localStorage.removeItem(STORAGE_KEY);
                return true;
            } catch (e) {
                return false;
            }
        }
    };

    global.ConsoleTeam = ConsoleTeam;
})(window);
