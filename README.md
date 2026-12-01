# Res-Trea · 重复文件查找与整理工具

[![.NET](https://img.shields.io/badge/.NET-11-512BD4?logo=.NET)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D6)](https://www.microsoft.com/windows)
[![Language](https://img.shields.io/badge/C%23-14-239120)](https://learn.microsoft.com/en-us/dotnet/csharp/)

Res-Trea 是一个基于 WPF 的 Windows 桌面应用，在本机与网络驱动器中查找**内容完全一致**的重复文件，按类型分类展示，并提供预览后移入回收站的安全整理流程。

---

## ✨ 当前功能

- **L0 完全重复检测** — 大小相同 + SHA-256 全文件哈希一致，零误判
- **五类型分类** — 图片 / 视频 / 文档 / 音乐 / 其他，类型筛选参与扫描加速
- **增量扫描** — 哈希缓存（`%LOCALAPPDATA%\DedupFinder\hashcache.tsv`），复用已算结果，支持取消后续扫
- **Windows 回收站** — 删除直接进系统回收站（可还原），列表内保留行并标记「已删除」
- **保留组标记** — 右键保留整组，持久化到 `kept-groups.txt`，重复扫描自动保留；淡蓝背景 + 蓝色左边框视觉区分
- **Shell 精确定位** — 打开文件位置使用 `SHOpenFolderAndSelectItems` P/Invoke，替代不可靠的 `explorer /select`
- **组号稳定绑定** — `DuplicateGroup.Id` 与内容绑定，排序/删除后组号不变
- **列表虚拟化** — 扁平行模型 + `Recycling` 虚拟化 + 像素滚动，10 万行流畅
- **三态表头排序** — 升序 → 降序 → 恢复分组视图；组整体移动不拆散
- **多扫描根** — 系统对话框多选 + 父子目录自动去重

## 🛠️ 技术栈

| 层 | 选型 |
|---|---|
| 运行时 | .NET 11（STS） |
| 语言 | C# 14 |
| UI | WPF（`VirtualizationMode=Recycling` + `ScrollUnit=Pixel`） |
| MVVM | CommunityToolkit.Mvvm（源生成器，零反射） |
| 哈希 | SHA-256（`System.Security.Cryptography`，硬件加速） |
| 文件枚举 | `FileSystemEnumerable<T>` |
| 回收站 | `Microsoft.VisualBasic.FileIO.FileSystem` |
| Shell P/Invoke | `SHOpenFolderAndSelectItems` + `CoTaskMemFree` |
| 缓存 | TSV 格式，每 2000 条落盘 |

> **零第三方 NuGet 包**（除 WPF/Mvvm 必要引用），仓库最小化。

## 🚀 快速开始

### 构建环境

- Windows 10 1809+ / Windows 11
- .NET 11 SDK（[下载](https://dotnet.microsoft.com/download)）

### 构建

```powershell
dotnet build DedupFinder.slnx -c Release
```

### 运行

```powershell
dotnet run --project src/DedupFinder/DedupFinder.csproj -c Release
```

或直接执行：

```
src/DedupFinder/bin/Release/net11.0-windows/DedupFinder.exe
```

## 📁 项目结构

```
DedupFinder.slnx
src/DedupFinder/
├── DedupFinder.csproj          # net11.0-windows, UseWPF
├── App.xaml / App.xaml.cs
├── MainWindow.xaml / .cs       # 主窗口
├── Models/
│   ├── FileEntry.cs            # 文件信息
│   ├── DuplicateGroup.cs       # 重复组（含稳定 Id）
│   ├── ResultRow.cs            # 结果列表行模型（组头 + 文件行共用）
│   ├── PlanItem.cs             # 预览计划条目
│   └── KindFilterItem.cs       # 类型筛选标签
├── ViewModels/
│   ├── MainViewModel.cs        # 核心 ViewModel（命令 + 数据 + 全部逻辑）
│   ├── Mvvm.cs                 # ObservableObject + RelayCommand<T>
│   └── PreviewViewModel.cs     # 预览确认
├── Views/
│   └── PreviewWindow.xaml      # 预览对话框
└── Services/
    ├── FileScanner.cs          # 文件枚举 + 类型预过滤
    ├── FileKindClassifier.cs   # 扩展名 → FileKind 映射
    ├── DuplicateDetector.cs    # SHA-256 分组，支持 useCache 参数
    ├── HashCache.cs            # TSV 缓存，键=路径+大小+mtime
    ├── KeptGroupStore.cs       # 保留组持久化（按 hash）
    ├── RecycleBinService.cs    # 回收站删除 + Shell.Application COM 还原
    ├── ShellHelper.cs          # SHOpenFolderAndSelectItems P/Invoke
    └── SizeFormatter.cs        # B/K/M/G/T 单位，无空格
```

## 🎨 视觉规范

| 元素 | 样式 |
|---|---|
| 普通组底色 | 白 `#FFFFFF` / 灰 `#F4F6F8` 交替 |
| **保留组底色** | 淡蓝 `#EFF6FF` / 深蓝 `#DBEAFE` 交替 |
| **保留组左边框** | 3px 蓝 `#2563EB` |
| **保留组头文字** | 深蓝 `#1E40AF` |
| 处置列 — 移出 | 绿 `#15803D` |
| 处置列 — 保留 | 蓝 `#2563EB` |
| 处置列 — 已删除 | 灰 `#9CA3AF` + 删除线 + 0.45 透明度 |
| 工具栏 | Segoe MDL2 Assets 图标 + ToolTip，无文字 |
| 日期格式 | `yy-MM-dd HH:mm` |
| 大小单位 | `B/K/M/G/T`，无空格 |

## 🗺️ 路线图

| 阶段 | 内容 | 状态 |
|---|---|---|
| M1 | L0 完全重复 + 结果页 + 回收站 | ✅ |
| M2 | 增量缓存 + 断点续扫 + Shell 定位 + 保留组 | ✅ |
| M3 | 规则删除 + 空文件夹清理 + 批量重命名 + 规则复制 | 🟡 |
| M4 | 文件名相似查重（L2 参考组） | 🔴 |
| M5 | 视频/图片同源识别（音频指纹优先，V2 可选） | 🔴 |

## 📝 需求规格

详细的需求规格与配置模型见 [requirements.md](requirements.md)。

## 📄 许可证

本项目仅供学习和个人使用。
