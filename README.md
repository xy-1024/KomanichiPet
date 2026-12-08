# KomanichiPet · 柯曼尼奇桌宠

一个 Windows 桌面宠物小黄鸡，纯 .NET Framework + WPF 实现，单文件 exe 即可运行，不需要额外运行时。

![preview](assets/preview.png)

## 功能

- **待机动画**：呼吸浮动 + 3~7 秒随机眨眼
- **看向鼠标**：窗口内头像会朝鼠标方向轻微歪头
- **打字互动**：敲键盘时脚下出现黄色小键盘，嘴巴张成 O 形、翅膀一上一下拍动；停手约 1.1 秒键盘消失、回到待机
- **拖动**：按住左键拖动任意位置
- **双击**：惊讶表情 + 头顶弹出 `!!` 气泡
- **右键菜单**：大小（小 / 中 / 大）、看向鼠标、总在最前、回到右下角、退出
- **记忆**：位置、大小、置顶、看向鼠标等设置保存在 `%APPDATA%\KomanichiPet\settings.txt`
- **透明窗口**：无边框、真透明背景、不抢焦点

## 运行

直接下载仓库里的 [dist/KomanichiPet.exe](dist/KomanichiPet.exe)，双击运行即可（12 MB，单文件，无需安装）。

首次运行会出现在屏幕右下角。

## 从源码编译

需要系统自带的 .NET Framework 4.x（Windows 10/11 默认已有），不需要安装 VS 或 Rust。

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译产物为 `KomanichiPet.exe`，四帧/多帧 PNG 以 `/resource:` 方式嵌进 exe，运行时无需外部素材文件。

## 目录结构

```
KomanichiPet/
├─ source/
│  ├─ Pet.cs          # 全部逻辑：窗口、动画帧、键盘钩子、状态机
│  └─ pet.ico         # 程序图标
├─ assets/            # 形象帧（透明 PNG，1536×1536）
│  ├─ idle.png        # 待机
│  ├─ blink.png       # 眨眼
│  ├─ talk.png        # 备用说话帧
│  ├─ talk_a.png      # 打字：O 形嘴 + 翅膀扬起
│  ├─ talk_b.png      # 打字：O 形嘴 + 翅膀收下
│  ├─ surprise.png    # 双击惊讶
│  └─ preview.png     # README 截图
└─ build.ps1          # 一键编译脚本
```

## 实现要点

- `Normalize()`：启动时把每帧裁掉透明边，再按统一内容高度缩放到 512×512 画布、底部居中对齐，保证不同帧切换时角色不跳动
- `OnTick()`（30ms）：按 `surprise > talk > blink > idle` 的优先级挑帧，并驱动浮动、挤压、蛋壳/键盘等状态
- `OnKeyDown`：`WH_KEYBOARD_LL` 全局低级键盘钩子（非侵入，只读取键码），触发键盘弹跳与键名气泡
- 窗口尺寸 = `petSize + 84`，多出来的边距留给气泡和键盘

## 自定义

- 换形象：把 `assets` 里同名 PNG 替换成你自己的透明图（建议 1536×1536、背景全透明），再跑一次 `build.ps1`
- 改大小档位：编辑 `Pet.cs` 中 `ApplySize` 与 `AddSize` 的三档数值
- 改键盘停留时长：`OnKeyDown` 里 `keyboardUntil = now.AddMilliseconds(1150)`

## 许可

形象素材为个人自制，代码可自由参考修改。