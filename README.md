# 雷诺自媒体工作台

Windows 自媒体工作台自适应版。支持在同一窗口打开抖音、小红书、X 和哔哩哔哩，并使用独立的 WebView2 配置保存各账号的登录状态。

## 构建和运行

安装 .NET SDK、.NET Framework 4.8 Developer Pack 和 Microsoft Edge WebView2 Runtime。在 Windows 上运行：

```powershell
dotnet build -c Release
.\程序\LeinuoMediaWorkbench.exe
```

首次运行会生成本地账号目录和工作台数据。AI 对话可使用 `OPENAI_API_KEY` 或 `DEEPSEEK_API_KEY` 环境变量。
