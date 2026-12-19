# 更新日志（Changelog）

## v0.1.0-alpha - 阶段一：工程脚手架与基础框架
- 初始化`BusyShop`项目结构（对齐`BusyCampfire`模板，支持`net9.0`、BaseLib与PCK自动打包）。
- 新增`BusyShopConfig`完整配置项及中英文本地化（`settings_ui.json`、`shop_ui.json`）。
- 新增`RuntimeModeCoordinator`与`RunModePatches`单人/联机运行模式门控。
- 注册3件新增商店遗物基础模型（`BargainBell`、`PackageService`、`EternalRuin`）及自定义美术图标与Mod封面图。
- 新增`tools/release.ps1`一键Release构建与发布包生成脚本。
