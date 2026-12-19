# 更新日志（Changelog）

## v0.2.0-alpha - 阶段二：4遗物槽位、确定性RNG与会话存档持久化
- 新增`ShopDeterministicRng`：为新增槽位、商店刷新、讨价还价与消费奖励提供独立确定性随机流，不消耗原版`PlayerRng.Shops`。
- 新增`BusyShopStateStore`与`ShopStateLifecyclePatches`：按玩家维度记录跨房间状态与当前商店会话状态，并随原版`SaveManager`自动持久化与清理。
- 新增`ShopRelicSlotPatches`：普通商店遗物槽位默认扩容至4个（可在设置中调至3~6个，保持商店专属遗物居右且自动去重），并在`NMerchantInventory.Initialize`前动态克隆`NMerchantRelic`节点、自适应间距与缩放。
- 新增`busyshop_test`开发者控制台命令（支持`relics`、`gold`、`state`子命令）。

## v0.1.0-alpha - 阶段一：工程脚手架与基础框架
- 初始化`BusyShop`项目结构（对齐`BusyCampfire`模板，支持`net9.0`、BaseLib与PCK自动打包）。
- 新增`BusyShopConfig`完整配置项及中英文本地化（`settings_ui.json`、`shop_ui.json`）。
- 新增`RuntimeModeCoordinator`与`RunModePatches`单人/联机运行模式门控。
- 注册3件新增商店遗物基础模型（`BargainBell`、`PackageService`、`EternalRuin`）及自定义美术图标与Mod封面图。
- 新增`tools/release.ps1`一键Release构建与发布包生成脚本。
