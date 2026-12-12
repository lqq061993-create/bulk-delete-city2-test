# 一次删除多个资产（测试版）

![一次删除多个资产，测试版](BulkDelete/Properties/Thumbnail.jpg)

《城市：天际线 II》批量拆除模组，版本 **0.1.1**。这是《批量删除》的子模组测试版，由 AI 制作，代码、界面和封面均由 AI 生成或迭代。[批量删除原项目](https://github.com/lqq061993-create/bulk-delete-city2)

**原版和测试版请二选一，避免重复订阅。** 测试版可单独使用。已有本地安装的玩家，请在本地版和订阅版之间选用一个。

[Paradox Mods 订阅](https://mods.paradoxplaza.com/mods/171548/Windows) · [GitHub 0.1.1 测试包](https://github.com/lqq061993-create/bulk-delete-city2-test/releases/tag/v0.1.1) · [本次修复、实机验收和下一步计划](NEXT.md)

## 0.1.1 有哪些变化

- 确认后被替换的目标会留待复核。打开跳过复核也不会直接拆掉替换后的资产。
- 设置的每批目标数也适用于小选区。一个目标的附属对象可能需要一起提交。
- 联用 [撤回上一步](https://github.com/lqq061993-create/UndoLastAction) 时，车辆和行人等移动对象会在拆除前提示。记录中断后，工具会停止继续提交并保留剩余目标。已经提交的部分可能无法撤回，请先核对历史。
- 建议两个模组都更新到 0.1.1。单独使用本模组时没有撤回功能。请先备份存档。

## 功能

- **四种选取方式。** 支持矩形、多边形、自由笔画和涂抹。涂抹可用圆形、方形或五角星笔刷，可调整大小、单击点涂或叠加多笔。
- **绘制时预览。** 拖动时高亮命中的资产。选区带淡色轮廓，半透明填色缓慢变换。大范围绘制时先显示部分预览，锁定后收集完整选区。
- **筛选和复核。** 按建筑分区、资产类别和地上、地下图层过滤，可设道路与管网的细分选项。锁定后可点选增删，查看影响范围。重要资产有额外的确认步骤。
- **分批拆除。** 大选区分帧处理，可暂停、继续或放弃剩余目标。红绿灯和过街斑马线有独立清理模式。
- **两种界面风格。** 工具面板支持经典和游戏风格切换，设置会自动保存。也可调整预览颜色与透明度。
- **可选撤回。** 装有 `UndoLastAction` 时，可使用其批量拆除撤回记录。撤回覆盖不足时，工具会单独请求确认。

## 使用

1. 打开推土机面板，按默认快捷键 `Ctrl+Shift+X` 或点击批量拆除按钮，进入工具。
2. 设定资产筛选和选取方式。使用涂抹时，选好笔刷形状和大小，按住左键划过目标。松开可查看预览，再涂可继续添加。
3. 锁定选区后复核目标，再确认拆除。面板提供经典和游戏风格切换入口。

Paradox Mods 的兼容范围为游戏 **1.7 系列**。0.1.1 已针对 **1.7.0f1** 完成离线构建和回归检查。其他构建在通过接口检查后可使用预览，拆除功能需针对相应构建校验。

反馈时可附上游戏版本、操作步骤和相关日志。[Paradox 论坛讨论帖](https://forum.paradoxplaza.com/forum/threads/bulk-delete-beta-0-1-feedback.1954924/) · [GitHub Issues](https://github.com/lqq061993-create/bulk-delete-city2-test/issues)

## 构建和安装

可在 [GitHub Releases](https://github.com/lqq061993-create/bulk-delete-city2-test/releases) 下载本地包。手动安装时，将压缩包内的 `BulkDelete` 文件夹解压到游戏用户数据目录下的 `Mods`。

从源码构建需要 .NET 8 SDK、Node.js 18 或更新版本及目标游戏的 Managed 程序集。在仓库根目录打开 PowerShell 7，按实际安装位置设置 `$game`，然后运行下列命令。

```powershell
Set-Location ./BulkDelete
$game = 'C:/Program Files (x86)/Steam/steamapps/common/Cities Skylines II'
$env:CSII_USERDATAPATH = Join-Path $PWD 'dist/_ui_stage'
npm --prefix ui ci
npm --prefix ui run build
npm --prefix ui test
./build.ps1 -GameInstallDir $game
./tests/verify_cecil.ps1 -GameInstallDir $game
./tests/run_tests.ps1 -GameInstallDir $game
```

退出游戏后可运行 `./install.ps1` 安装到 `Mods/BulkDelete`。安装器把旧版本保存在游戏数据目录旁边的 `Cities Skylines II - BulkDelete Backups`，避免游戏重复加载。运行 `./publish.ps1` 可生成本地安装包。
