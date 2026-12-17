# 新纪元 2.0 · NewEra2

《新纪元》是一个 WorldBox 模组。文化积累知识，城市研究技术，书籍把成果带到别处。你可以让世界自行发展，也可以干预王国决策，再从史册里追踪这些变化。

当前开发版为 `2.0.0-alpha.1`，已在 Windows 版 WorldBox `0.51.2` 与 NeoModLoader（NML）环境中做过专项验证。技术路径、节点和数值仍在调整。[版本信息](mod.json) · [设计与开发进度](https://github.com/xuanz421/NewEra-Obsidian)

## 安装与首次使用

1. 在 WorldBox 中安装并启用 NeoModLoader，退出游戏。
2. 解压本仓库的 [main 源码包](https://github.com/xuanz421/NewEra2/archive/refs/heads/main.zip)。将含 `mod.json` 的那一层放到游戏的 `mods/NewEra2/`，确认 `mods/NewEra2/mod.json` 与 `Source/`、`Locales/`、`default_config.json`、`icon.png` 同级。
3. 启动游戏，在底部工具栏打开「新纪元」。首次体验可先用「城市索引」进入一座城市，再到「技术记录」查看各地的突破与研究者。

## 观察世界

| 想了解什么 | 在哪里看 |
| --- | --- |
| 两座城市的研究有何差异 | 在城市科技页查看本地积累、突破与馆藏，再用「技术记录」按标签和年代筛选。 |
| 一个王国由谁治理 | 在王国行政中枢查看国策、任官和本国史册。再次点击已锁定的政策可交还自动管理。 |
| 王国消亡后留下了什么 | 在「历史记录」按王国、城市、文化或氏族查阅。建国、灭国、城市易主、历代国王任期等大事随世界存档长期保留。 |
| 如何追踪一个人的一生 | 从人物履历加入收藏，在「收藏档案」翻阅。取消收藏保留已有档案，停止为后续普通事件延长留存。重新收藏可恢复跟踪，单独确认删除才会清理档案独有的旧记录。 |

普通事件共用 1,500 条近期记录预算，在任记录优先保留。收藏可以收录仍可查到的经历，已经淘汰的细节无法补回。

## 导出史料

在史册点「导出记录」，跨页勾选或全选当前筛选结果，点「复制」或「保存 MD」。切换筛选会清空勾选。「打开目录」可定位 UTF-8 文件，目录为 `Application.persistentDataPath/NewEra2/Exports`。

「AI 指令」提供王国编年史、城市地方志、人物传记、技术沿革、氏族史五种提示词。点选复制后，由玩家把提示词和选录一起交给外部写作工具。

## 本地开发

工程使用 C# 12 和 .NET Framework 4.8。安装支持 C# 12 的 .NET SDK，准备带有游戏程序集和 NML 的测试副本。在仓库根目录执行以下命令，将 `GameRootRelative` 换成从仓库根目录到游戏目录的相对路径。

```powershell
dotnet build NewEra2.csproj -c Release -p:GameRootRelative=../WorldBox
```

[项目文件](NewEra2.csproj) 定义程序集路径和 Debug 测试开关。[ModClass.cs](Source/ModClass.cs) 注册系统、事件与年度结算。[专项验收脚本](Scripts/run-ne2-acceptance.ps1) 直接读取项目文件中的游戏路径，会临时替换测试副本的模组。运行前确认该路径指向专用副本，并关闭已有游戏进程。

```powershell
./Scripts/run-ne2-acceptance.ps1 -HistoryExportOnly
```

[感谢目录](CREDITS.md) 区分设计参考和代码借鉴。使用、移植或改写外部代码时，请在相应源码用 `//` 标明来源，并补充借鉴对象。[WorldBox 开发知识库](https://github.com/xuanz421/WorldBox-KnowledgeBase)
