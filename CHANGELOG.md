# 更新日志（Changelog）

## v0.6.0-alpha - 阶段六：联机动作同步与兼容性加固
- **商店刷新与讨价还价联机同步**：新增基于BaseLib`ICustomTargetedMessage`（位置定向可靠消息队列）的`ShopRefreshNetMessage`与`ShopBargainNetMessage`。联机模式下，本地发起商店刷新或讨价还价后会广播至所有队友端，各端以确定性RNG按序重演扣费、商品重生、打包服务流转与价格倍率，避免联机不同步。
- **多玩家库存隔离加固**：
  - `ShopPackageService`不再依赖本地UI库存`NMerchantRoom.Instance`，改为通过`MerchantSynchronizer.GetInventoryFor(player)`精确解析任意玩家库存，并在`MerchantSynchronizer.OnMerchantEntered`后为所有玩家同步激活待命中的打包服务。
  - 商店内读档或重复初始化UI时，已激活的打包服务批次会自动重算遗物0金币显示。
  - `ShopRefreshService`并发防重入锁由全局布尔改为按`player.NetId`隔离，并在`RunManager.CleanUp`时统一清理刷新、阳伞与砍价瞬态状态。
- **修复**：修复`ShopSpendingRewardService`在全部消费里程奖励领取完毕后因值类型默认值判断失误导致进度条未显示“消费奖励：已全部领取”的问题。
- **文档更新**：同步更新`README.md`至全6阶段完整说明。

## v0.5.0-alpha - 阶段五：3件新遗物完整玩法逻辑
- **讨价还价铃（Bargain Bell）**：持有时普通商店顶部显示“讨价还价”按钮，每店可用1次；点击进入选品模式后点选任意付费商品，按独立确定性随机流与配置概率（默认50%降价30%、30%不变、20%涨价15%）实时重算价格并弹出结果提示，买走后自动清除防误刷标记。
- **打包服务（Package Service）**：拾起时自动移除牌组中1张基础打击与1张基础防御并进入`Pending`蓄能态；本商店刷新后或进入下一家普通商店时激活，使本轮全部遗物槽位变为`0金币`。拿取任意件免费遗物仅消耗该槽位（防止补货员补出新遗物继续白嫖），拿取后离店或再次刷新转为`Consumed`失效；若一件未拿直接离店则自动保留`Pending`至下一家普通商店。
- **永恒毁灭（Eternal Ruin）**：拾起时弹出可取消的牌组选牌界面，筛选所有带`永恒（Eternal）`特性的卡牌，选中后剥离永恒特性并永久移出牌组。

## v0.4.0-alpha - 阶段四：商店刷新服务与消费里程奖励
- **付费/免费商店刷新服务**：在普通商店顶部新增刷新按钮，支持递增费用配置（默认50金币起、每次+25金币），领主的阳伞自动全买后可免费刷新1次且不计入涨价次数。刷新使用独立确定性随机流原地重生职业牌、无色牌、全部遗物与药水槽位并同步UI与手柄导航，且不消耗原版`PlayerRng.Shops`；存在未领免费遗物或已砍价商品时弹出防误刷确认框。
- **消费里程奖励（150/300/500）**：同一普通商店内累计花钱（含商品购买与付费刷新，不含领主的阳伞免费自动购买）达配置阈值时，自动弹出原版奖励界面发放随机药水、3选1卡牌、随机遗物奖励（跨多档位合并一次弹窗），并在商店顶部实时显示下一档位消费进度。
- **测试命令扩展**：`busyshop_test`新增`refresh`与`spend [金额]`子命令，便于游戏内快速验证刷新与消费里程。

## v0.3.0-alpha - 阶段三：原版商店遗物增强
- **餐券（Meal Ticket）**：保留进店回血，新增离开普通商店时额外触发一次回血（默认1.0倍，可配置），并附带0.4秒视觉缓冲。
- **会员卡（Membership Card）**：在原版50%折扣基础上，本商店每累计购买3次商品（可配置次数与幅度，删牌是否计入可开关），额外叠乘10%折上折（付费商品最低1金币，免费商品保持0金币）。
- **巨口储蓄罐（Maw Bank）**：在商店花钱后不再永久失效，改为休眠5层（可配置），遗物图标角标显示剩余休眠层数倒计时，归零后自动恢复激活并立即生效。
- **招财鱼（Lucky Fysh）**：同一商店内每购买3张付费卡牌，额外触发一次招财鱼金币奖励（购买遗物/药水/删牌不打断计数，免费牌与阳伞自动购买不计入）。
- **领主的阳伞（Lord's Parasol）**：自动全买流程与玩家手动购买统计上下文隔离；删牌选择改为可取消；自动购买完成后为本商店授予1次免费刷新资格（供阶段四商店刷新系统使用）。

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
