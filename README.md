# 污秽作弊模组

LocalExile 作弊模组，从 LE.trade 拆分而来（地图透视在 0.4.10 之前一直位于 LE.trade 中）。

所有功能都需要 LECE，并在游戏内的 LECE 模组菜单中开关。

- **地图透视（F9）：** 地图轮廓、到传送点、检查点、出口、目标和首领的虚线路径、地图上的怪物和怪群，以及物品过滤器标记的红星物品。
- **地图图标：** 以彩色标记显示神龛、保险箱、精华、裂隙、仪式、先祖秘藏及其他玩法机制、传送点和出口，包括游戏在你发现前隐藏的图标；大地图（Tab）上显示名称。
- **自动按键（F10，默认关闭）：** 生命或魔力药剂低于设定百分比时使用、功能药剂效果结束时使用、增益缺失时施放增益技能（`T=blood_rage, R=steelskin`）、稀有和传奇敌人附近按计时施放技能（`Q=4`）、生命低于设定百分比时残血退出（`/exit`）。在城镇、藏身处、聊天框聚焦或死亡时不会生效。
- **战斗与刷图信息：** 稀有和传奇敌人上方的生命条、附近精英列表、DPS 统计（周围敌人每秒损失的生命、峰值、总量）、区域停留时间、击杀数、每小时经验。

## 构建

```
dotnet build mods/filthy-cheater-mod -c Release -p:LocalExileRoot=<LocalExile 文件夹>
```

将服务端部分构建到 `<LocalExile>\Mods\Binaries\filthy-cheater-mod\`；如果存在 LECE SDK（`-p:LeceSdk=<路径>`），还会将客户端部分构建到 `<LocalExile>\Client\Mods\filthy-cheater-mod\`。

## 安装

Waypoint：在“模组 > 浏览”中安装，或使用“其他模组仓库”添加 `github.com/Woofeddd/filthy-cheater-mod`。使用地图透视前，请先在 Waypoint -> 设置 -> LECE 中启用 LECE。

## 检查

```
dotnet run --project tests/selfcheck -c Release
```

校验客户端的规则解析、按键名称、图标种类和数字格式。

## 发布

```
scripts/package-release.ps1 -LocalExileRoot <LocalExile 文件夹>
```

构建 `release/filthy-cheater-mod-<版本>.zip`（及 `.sha256`）：将其附加到以 `filthy-cheater-mod-v<版本>` 为标签的完整 GitHub Release，对应提交的 `mod.json` 和 `mods.json` 需带有该版本号。
