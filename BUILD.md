# 玉环运行插件完整源码

此目录包含运行插件的全部C#源码、可移植安装脚本及玉环自制毛色、眼睛、静态轮廓与嘴型修正表和管理页立绘。没有游戏程序集、用户存档、完整照片或原生动画；不包含历次美术制作实验。资源和运行验证限制见portable/使用说明.md。

使用Windows PowerShell 7，在当前目录执行：

```powershell
pwsh -NoProfile -File ./scripts/Build-PortableSource.ps1 -GamePath 'D:/SteamLibrary/steamapps/common/My Time at Sandrock'
```

构建从你自己的合法本机游戏及BepInEx安装读取引用，使用Windows自带.NET Framework 4 csc，所有输出位于work目录。不会安装、启动游戏或访问存档。当前代码的精确游戏版本限制仍生效。

重建同时执行身份、宠物状态变化、路径检查和原生材质生命周期模拟；任一失败会中止。可单独运行scripts/Test-IdentityRuntime.ps1及scripts/Test-NativeLook.ps1，它们不依赖游戏、私有样本、Python或RTK，也不访问存档。这些是纯逻辑检查，不能替代实际游戏验收。

## 存档与启动

scripts/Backup-Saves.ps1 将单个 Steam 账号的 1084600 目录复制到 work/backups 下的新目录。非默认 Steam 目录用 -SteamPath 指定，多账号必须用 -SteamAppDirectory 传入对应的 1084600 目录。先确认 Steam 没有另一台设备正在运行、云存档已同步。只在游戏未启动时运行备份。检查清单时可加载 scripts/SaveSnapshot.ps1，再运行 Get-SaveSnapshotComparison -ManifestPath 清单路径 -VerifyBackup，同时核对原目录与备份副本。

scripts/Launch-IsolatedTest.ps1 会通过当前 Steam 客户端请求启动游戏。必须先完全安装独立测试包、确认本机账号及隔离路径、完成新备份并核准本轮测试时段。传入 -SteamPath、-GamePath、-BackupManifest 和 -DeadlineUtc，截止时间只用于启动前检查，脚本不会自动关闭游戏。遇到冲突须取消启动，核实没有本轮游戏进程后撤销安装，再次核验正式目录。没有检测到冲突日志不能证明云端同步成功。

## 性能与玩法核对

`scripts/Test-FrameTrace.ps1` 以 C# 构造连续帧，再由 Python 复核异常帧号。以下命令只读取测试结束后的归档。根目录参数用于核对记录中的路径，不访问正式档。

```powershell
python scripts/check_frame_trace.py --root 'D:/Game/BepInEx/plugins/YuhuanPet/state/saves' work/native work/texture work/custom
python scripts/check_pet_activity.py work/play --expected-root 'D:/Game/BepInEx/plugins/YuhuanPet/state/saves'
python scripts/check_pet_meal.py work/meal --expected-root 'D:/Game/BepInEx/plugins/YuhuanPet/state/saves' --item 91 --count 2
```

将路径和物品号、数量换成本轮实际值。逐帧对照区分整帧、外观代码、保护检查、垃圾回收及异步图形计时。图形数据不可用时保留空值。加载的 `startup` 字段从视图通知后的第一帧开始，覆盖 179 个完整间隔。`load` 列出 180 帧游戏计时的统计摘要。不要把两个不同计时源直接相减。只要入口、实际喂食控制器、库存或成长存在歧义，就不能宣称快捷喂食已核实。派遣收据、睡眠标志和攻击计数不替代现场观察。分析工具不会写入存档。

## 只读验收工具

scripts/check_game_frames.py 支持位置参数顺序 ABBA、无玉环、原生外观玉环、定制玉环，再加 --bindings 和包含首次出现、互动与返回世界的单次进程日志。combinedScreeningPassed 仅在两项筛查均通过时为真。没有 --bindings 时仅报告帧数据，退出码非零。完整核验用 scripts/check_scene_identity.py，将近景归档中的 LogOutput.log（同目录须含 official.json 和事件子目录）和每组的证据目录、退出审计一起输入，仅支持 native-paced-v26 协议 6，详见 --help。超过 3 毫秒的绑定会被列入复查。此值为工程筛查阈值，仍需实机检查。


scripts/Get-DesktopReadiness.ps1仅查询已有测试进程和窗口状态，不抢焦点、不截图、不发送输入。必须提供包含Id、Path、StartUtc的进程记录；Ready不代表授权。scripts/Collect-TestEvidence.ps1通过GamePath定位YuhuanPet/evidence，只复制到源码目录work的新目录，不覆盖旧证据。

可选安装Python 3后，下面的证据检查不需要运行游戏或访问正式存档：

```powershell
python -B -m unittest discover -s tests -p 'test_*evidence.py'
python scripts/verify_cat_continuity.py --evidence 'work/本轮证据' --original-audit 'work/正式目录核验.json' --expected-root 'D:/SteamLibrary/steamapps/common/My Time at Sandrock/BepInEx/plugins/YuhuanPet/state/saves' --owner-id 8000
```

owner-id须使用实际玩家身份。verify_cat_identity.py用于首次招募，要求初始档无玉环；verify_cat_continuity.py用于已有玉环再次保存重启，要求原生反序列化时已经恢复，不能用就绪后重新生成冒充。二者不能互相替代，证据通过也不表示美术或全部玩法通过。
