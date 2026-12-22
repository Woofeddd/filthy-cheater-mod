# 污秽作弊模组

LocalExile 的插件框架，风格仿照 ExileApi / PoeHud，将作弊功能作为内置插件，从 LE.trade 拆分而来（地图透视在 0.4.10 之前一直位于 LE.trade 中）。

所有功能都需要 LECE 1.8.1 或更高版本。按 **F12** 可打开设置窗口“污秽作弊模组设置”（或与 LECE 的叠加层一起，按 Insert 打开）：左侧是核心、主题编辑器以及带有各自开关的插件，右侧是选中的页面。设置按配置档案（profile）分别保存，每个插件一个文件。主题编辑器中有两个字体大小滑块：“设置面板字体大小”控制设置窗口及其页面，“非面板字体大小”控制显示信息、标签等叠加内容；两者都随当前主题一起保存。

## 内置插件

仿照 [ExileApiPlugins](https://github.com/Qvin0000/ExileApiPlugins) 制作，名称和设置相同；标注为关闭的插件在你手动开启之前保持关闭：

- **高级提示**（关闭）：物品等级、每条词缀的阶级与数值范围、武器 DPS。
- **高级迷宫布局**（Delete）：你自己服务器当天的迷宫布局。
- **开发树**（关闭；Num9、Num6、Num5）：显示插件能读取到的内容。
- **DPS 统计**（关闭）、**击杀统计**（关闭）、**杂项信息**、**经验条**、**技能 DPS**：关于你自身和所在区域的各种数值。
- **精英列表**（关闭）、**生命条**（关闭）：周围敌人的生命值。
- **图标生成器**与**小地图图标**（关闭）：地图上的图标；前者决定显示哪些图标，后者用你所安装游戏中的图片将它们绘制出来。
- **物品提示**：你的物品过滤器标记的掉落物。**预加载提示**（F5）：当前区域里有什么。
- **地图交换**：仓库中三张相同的地图、已完成的地图，并在打开异界图鉴时于旁边显示每种地图你拥有多少以及还有哪些尚未完成。
- **天赋树规划**：从任意 Path of Building 支持的链接或代码中，找出一个流派还缺哪些天赋、哪些天赋不属于该流派：天赋树地址（pathofexile.com、poeplanner.com、poeskilltree.com、poeurl.com）、流派链接（pobb.in、pastebin.com、poe.ninja、maxroll.gg、pob.codes、rentry.co、poedb.tw）以及流派代码。流派链接只会在你按下按钮时从对应网站加载一次。
- **自动拾取**（关闭；按住 F1）：拾取物品。**自动存仓**（关闭；F3）：把物品放入你选择的仓库页。
- **雷达**，仿照 ExileApi 的同名插件：地图上整个区域的轮廓、具名目标，以及在地图和地面上通往这些目标的路径。目标位于模组数据文件夹中的 `Radar\targets.json`；原版插件的同名文件同样适用。具名地形需要模组的服务端部分，并且该区域由服务器自行生成。

本模组不请求 LECE 的原始内存访问权限，因为模组目录不允许该权限。因此它无法得知你把地图缩放到什么程度：请在小地图图标中手动设置一次地图缩放；天赋树规划和地图交换会显示列表，而不是在天赋树和异界图鉴上做标记。

自定义图片：把你已有的 ExileApi 贴图文件（`healthbar.png`、`healthbar_bg.png`、`directions.png`、`currency.png`、`item_icons.png`、`sprites.png`、`preload-new.png`、`preload-end.png`、`menu-colors.png`）放入模组数据文件夹中的 `textures` 文件夹。本模组不自带任何图片；没有这些文件时，它会绘制自己的图形。

本模组自有的插件：

- **地图透视**（关闭；F9）：地图轮廓、通往出口、目标和首领的追踪线、怪物，以及游戏本身会隐藏的图标。
- **自动按键**（关闭；F10）：药剂、增益技能与定时技能、残血退出（`/exit`）。在城镇、藏身处、聊天中或死亡时绝不触发。

自动拾取、自动存仓和自动按键会替你按下键盘和鼠标按键。

## 自定义插件

插件位于 `<LocalExile>\Client\Mods\.data\filthy-cheater-mod\Plugins\`，模组更新后仍会保留：

- `Source\<Name>\<Name>.csproj`：每次启动时以及通过“核心 > 立即编译源码”时编译。需要 .NET 10 SDK。
- `Compiled\<Name>\<Name>.dll`：按原样直接加载，无需 SDK。

新增和更改的 DLL 会在你游玩时加载。与任何程序一样，插件可以完全访问你的电脑：请只使用你信任的插件。

可从 [examples/HelloPlugin](examples/HelloPlugin) 开始：把该文件夹复制到 `Source`。项目文件只有一行，模组会在它旁边写入引用。一个完整的插件：

```csharp
public sealed class MySettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    public RangeNode<int> Size { get; set; } = new(14, 5, 50);
}

public sealed class MyPlugin : BaseSettingsPlugin<MySettings>
{
    public override void Render()
    {
        foreach (var e in GameController.EntityListWrapper.Enemies(cells: 60))
            if (GameController.Game.Camera.TryWorldToScreen(e.Position, out float x, out float y))
                Graphics.DrawCircle(new(x, y), Settings.Size, OverlayColors.Bad);
    }
}
```

| | |
|---|---|
| 可重写的方法 | `OnLoad`、`Initialise`、`Tick`、`Render`、`AreaChange`、`EntityAdded`、`EntityRemoved`、`OnSettingsChanged`、`DrawSettings`、`ReceiveEvent`、`OnUnload` |
| 设置 | `ToggleNode`、`RangeNode<int/float>`、`HotkeyNode`、`ColorNode`、`ListNode`、`ChoicesNode`、`TextNode`、`TextsNode`、`ColorsNode`、`ButtonNode`、`EmptyNode`（标题）；标签、提示与分组使用 `[Menu]` 设置 |
| `GameController` | `Player`、`Entities`、`EntityListWrapper`（`Enemies`、`Distance`、`IsHostile`、`GetName`）、`Area`、`InCombatArea`、`LeftPanel`、`UnderPanel`、`PluginBridge`、`MainRunner`（协程）、`SoundController`、`ItemData`、`Server`、`Game`（LECE 的全部服务） |
| `Graphics` | `DrawText`、`DrawLine`、`DrawBox`、`DrawFrame`、`DrawCircle`、`DrawImage`（PNG）、`LowLevel`（ImGui 窗口、表格、图表） |

如果某个插件持续抛出异常，它会被停用；其他插件照常运行。“核心 > 显示调试窗口”会显示每个插件每帧的耗时。

为 ExileApi 编写的插件不能原样运行：它们读取的是游戏内存，而在这里由 LECE 的服务取而代之。

## 致谢

创意、名称、菜单以及内置插件的功能都来自以下项目。感谢这些项目的作者：

- [ExileApi](https://github.com/Qvin0000/ExileApi)：作者 Qvin0000，脱胎于 PoeHud，参与开发的还有 Stridemann、zaafar、TehCheat、sychotixdev 以及其他[贡献者](https://github.com/Qvin0000/ExileApi/graphs/contributors)。
- [ExileApiPlugins](https://github.com/Qvin0000/ExileApiPlugins)：作者 Stridemann、Qvin0000 和 DaxxTrias。
- [Radar](https://github.com/exApiTools/Radar)：作者 instantsc、DetectiveSquirrel、ChandlerFerry、sTafnio 和 Eric5766。

这里的代码是为 LECE 重新编写的；本仓库不包含上述项目的任何代码、图片或目标列表。它们与本模组无关：反馈问题时请找本模组，而不是找它们。

## 构建

```
dotnet build mods/filthy-cheater-mod -c Release -p:LocalExileRoot=<LocalExile folder>
```

将服务端部分构建到 `<LocalExile>\Mods\Binaries\filthy-cheater-mod\`；如果存在 LECE SDK（`-p:LeceSdk=<path>`），还会将客户端部分构建到 `<LocalExile>\Client\Mods\filthy-cheater-mod\`。

## 安装

Waypoint：模组 > 浏览，或通过“其他模组仓库”添加 `github.com/Woofeddd/filthy-cheater-mod`。要使用地图透视，请先在 Waypoint -> 设置 -> LECE 中开启 LECE。

## 检查

```
dotnet run --project tests/selfcheck -c Release
```

先对纯逻辑运行断言（`-- logic`），然后（`-- host`）在 LECE 自己的宿主中，用模拟游戏运行已构建的客户端 DLL 及其中所有插件：菜单、热键、设置、配置档案、编译并重新加载插件。需要 LECE 仓库以 Release 配置构建，并与 SDK 放在同一位置（`-p:LeceHostDir=`）。

## 发布

```
scripts/package-release.ps1 -LocalExileRoot <LocalExile folder>
```

构建 `release/filthy-cheater-mod-<version>.zip`（另附 `.sha256`）：将其附加到 GitHub 上一个完整的 Release 中，标签为 `filthy-cheater-mod-v<version>`，且对应提交中的 `mod.json` 和 `mods.json` 要带有该版本号。
