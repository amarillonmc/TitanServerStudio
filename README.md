# Titan Server Studio

用于本版 Titans Tech 服务端的 Win32 配置编辑器，独立版支持简体中文和英文。普通 GS、城战 GS 各自读取本实例的文件映射，TitanCS 提供服务器列表、黑名单、下载更新三页。独立版还可维护暂未开启的活动，以及启动或重新建立连接时才读取的配置。

## 使用独立版

在窗口右上角的「界面语言」选择 English 或简体中文。程序将选择记在当前 INI 的 `[Interface]` 节（`Language=en` 或 `Language=zh-CN`）。切换时可继续编辑当前草稿，配置中的物品、NPC、消息与商城文案保留原文。

To use the standalone editor in English, choose **English** from the language list at the upper right. The editor remembers your choice the next time you open it.

1. 解压 `TitanServerStudio-win32.zip`，在安装了 .NET Framework 4.8 的 Windows 上运行 `TitanServerStudio.exe`。
2. 在「配置目录」选择包含 `data`、`SCFData` 的服务端根目录，以及包含 `Data\InGameShopScript` 的客户端根目录。普通服和城战服应各自指定实际实例目录。可以使用同目录的 `TitanServerStudio.ini`，或通过 `--config 文件名` 指定配置。
3. 选择实例，通过名称、槽号或文件名搜索。表格支持按节、行格式、内容查找和新增、复制、删除。在 INI 中，「从字段清单添加」列出本版读取、但当前文件尚未填写的字段。表格会标明生效方式。地图、刷怪、传送门等配置中的坐标或矩形可直接在 ATT 地形上选择。积分店、VIP 商店及机器人装备的物品字段也可按名称挑选。
4. 「保存」只写文件。「Reload 已保存配置」调用所选服务的窗口命令。商店或掉落袋管理页会记录已保存的槽位和 NPC 出生点变更，在发送重载前核对实例映射。服务未启动时可先保存。「刷新目录」会重新读取路径与功能开关。

新版 GS 会报告角色、已绑定的实例工作目录和就绪状态。旧版 GS 只支持它原有的菜单命令。发送前请按启动器核对确认窗口中的进程、实例目录和操作。TitanCS 通过所选实例中的 TitanCS.exe 和原生菜单识别。独立版与服务窗口需处于可交换 Windows 消息的会话与权限级别。窗口处理完请求后，可在服务日志中核对每个加载器的结果。

## 编辑分段脚本

打开 `SCF_BotRacer.txt` 后，左侧直接列出四段。选中一段即可新增、复制或编辑该段的记录，保存时程序按 GS 读取器的字段顺序写回。

| 段号 | 内容 | 每行字段数 |
| --- | --- | --- |
| 1 | 起点与检查点的 Bot 编号、职业和名称 | 3 |
| 2 | Bot 穿戴的装备和槽位 | 6 |
| 3 | 起点与检查点各自的地图、坐标和公告 | 8 |
| 4 | 按名次排列的金币、会员币和物品奖励 | 19 |

只写了第一段的文件也可以直接选「排名奖励」。新增记录时会按读取顺序补上缺少的段号与 `end`。对于刷怪表和基础任务，同号段可以出现多次，用表格上方的组选择框切换。基础任务的主记录与明细在同一组中。系列任务和带 `BEGIN_STATE` 的自定义任务按任务、阶段和分支编辑。

程序内置了基础配置、Bot 和 SCF 扩展配置的分段清单。源码仓库的 `Catalog/CoreSections.tsv`、`Catalog/BotSections.tsv`、`Catalog/ExtendedSections.tsv` 分别列出段号、用途、行格式与读取位置。打开工作区旧版自定义宝石表时，原来的第 13 列作为成功率显示。修改并保存该表时，程序在成功率前补入本版 GS 读取的「最多孔数」，默认 0 表示不限。

## 部署 GS 内置菜单

在计划维护时段，使用 `TitanGameServer-Studio-win32.zip` 中的对应目录。把 `GameServer\` 中的三个文件放到普通 GS 可执行文件旁，把 `GameServerCS\` 中的三个文件放到城战 GS 可执行文件旁。核对两个目录中 `TitanServerStudio.ini` 的 `ClientRoot` 后，以原来的实例工作目录启动。新菜单位于 **Server Configuration → Edit reloadable settings…**。

编辑窗口在本 GS 进程内运行。窗口固定在打开它的实例，使用 GS 启动时装入内存的 Data、Shop 和 EventBag 路径。即时页按编译分支、字段及活动条件筛选。每页可以单独「保存」，也可以「保存并立即 Reload」。修改商城客户端展示或版本后，还需按下文发布至玩家客户端。

| 配置 | 运行时行为 |
| --- | --- |
| 刷怪、NPC、怪物属性 | Monster Position Reload 会重新生成怪物、NPC 和相关活动。活动怪物表根据已生效的活动开关读取。 |
| 原有 Shop / EventBag 路径 | 修改原文件内容可用相应菜单重载。改动 SCF_Connect.ini 让原槽改指新文件，需要重启该实例。 |
| 地形、实例身份和端口 | ATT 资源可预览，地形映射和监听在启动时读取。Serverinfo 的 ConnectMemberLoad 改动可经 Option 作用于后续登录。 |
| TitanCS、TitanLinkServer | TitanCS 更新参数可重载，监听和防洪在启动时读取。Link 的 MySQL 参数在新建连接或重连时读取，许可名单在启动时读取。 |
| 二进制资源 | 命中图可按方向绘制和导入。密钥、认证表、校验文件支持路径、格式校验、导入与导出。 |

## 商店、NPC 与掉落袋

在「NPC 商店」或「活动掉落袋」中可直接打开原版槽，也可以进入注册管理页创建新文件。原版 29 个商店中，Moss 单独按五组管理。普通货架按物品尺寸显示占位。掉落袋区分基础格式与扩展格式，可编辑物品、地图限制、掉落条件和选项。

新版 GS 在每个实例的 `StudioBindings.ini` 中登记扩展商店 29–63、扩展掉落袋 84–255。商品和掉落内容仍存于服务端的 `Data\Shops` 与 `Data\EventItemBags`。新商店按 NPC 类型、地图、出生坐标匹配，NPC 出生点继续写入实例实际使用的 Data10 刷怪文件。同一 NPC 类型在其他坐标可以继续提供原有服务。货架和出生点都变化时，编辑器会分别请求商店与怪物重载。

新掉落袋可绑定怪物、限定地图、设定万分制触发率。已有活动槽也可编辑，独立版支持把原槽另存并改绑。城战专用槽 40–42 在城战实例中提供。新增的扩展注册需要使用本次构建的 GS。

扩展注册使用 Unicode 文件名，可使用中文、空格和括号。改绑原版槽时，路径须能由 GS 的系统 ANSI 代码页表示，并能放入原版 255 字节路径字段。独立版已验证 240 字符的中文文件名，旧 CLR 宿主中总路径超过 260 字符的情况尚未验证。

## CashShop 双端发布

道具商城页面把分类、礼包、商品、横幅和版本放在一起维护。可以从礼包选商品、调整顺序、预览关联展示，并分别修改服务端字段和客户端描述。纯客户端记录会保留。

保存时，编辑器写入服务端的 `SCFData\PointsShops\WzShop`，并在指定客户端的 `Data\InGameShopScript\<脚本版本>` 中生成 `IBSCategory.txt`、`IBSPackage.txt` 和 `IBSProduct.txt`。横幅使用独立的 `Data\InGameShopBanner\<横幅版本>`，版本更新时会带上关联的本地图片。当前工作区的脚本版本为 `512.2014.049`。发布给玩家时应分发对应版本目录，客户端在重新进入角色时取得商城版本。

礼包可指定实际发给购买者或受赠者的商品规格、数量及顺序。新版 GS 用 Option Reload 读取 `SCF_CashShop_Bundle.txt`，按礼包核对余额和仓库空位，每次成功购买或赠送只扣一次款。原有礼包继续使用原发放逻辑，直到操作者为该包配置发放清单。使用可视化发放清单的实例需要部署本次 GS。旧商城 Data47 和 Data48 有各自的原生读取入口。

## 写盘与构建

编辑已有文本时保留原编码、注释和未修改内容。多文件保存前会检查外部变更。保存失败时按事务恢复，原件和清单位于当前 Windows 用户的 `%LOCALAPPDATA%\TitanServerStudio\History`。

从源码运行 `./Build.ps1` 可得到 x86 Release。项目使用 VS Build Tools 的 MSBuild 和 .NET Framework 4.8 targeting pack，配置清单已嵌入程序。工作区中可运行 `./Build.ps1 -BuildServers -Package` 构建两个 GS 并打出两个压缩包。已有原生构建时可使用 `./Build.ps1 -Package -NativeBin <目录>`。

Tests 目录中的 PowerShell 脚本覆盖运行包与城战模板的字节往返、多文件回滚、窗口内保存和重载、商城双端写回、地图坐标、商店和掉落袋扩展，以及两个 GS 的托管宿主。写入测试使用临时副本。
