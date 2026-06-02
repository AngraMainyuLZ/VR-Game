# VR-Game

这是一个 Unity VR 项目仓库。请使用 Unity Hub 打开项目，不要直接双击场景文件或手动移动项目目录中的文件。

## 环境要求

- Unity Hub
- Unity Editor：请使用项目指定版本
- Git
- Git LFS：如果项目中包含大体积资源，建议安装

Unity 版本可以在以下文件中查看：

```text
ProjectSettings/ProjectVersion.txt
```

## 下载项目

首次下载项目：

```bash
git clone https://github.com/AngraMainyuLZ/VR-Game.git
cd VR-Game
```

下载后还需要执行：

```bash
git lfs install
git lfs pull
```

## 用 Unity Hub 打开项目

1. 打开 Unity Hub
2. 点击 `Add` / `Add project from disk`
3. 选择本仓库根目录 `VR-Game`
4. 使用项目要求的 Unity 版本打开
5. 第一次打开时 Unity 会自动生成 `Library/` 等本地缓存目录，等待导入完成即可

## 重要说明

以下目录或文件是 Unity 自动生成的本地文件，不需要提交到 Git：

```text
Library/
Temp/
Obj/
Build/
Builds/
Logs/
UserSettings/
.vs/
```

这些内容已经通过 `.gitignore` 处理。每个人本地都会自动生成自己的版本。

## 日常协作流程

开始工作前，先拉取最新代码：

```bash
git pull
```

完成修改后提交：

```bash
git status
git add .
git commit -m "简短说明这次修改"
git push
```

如果多人同时修改了同一个 Unity 场景、Prefab 或配置文件，可能会产生冲突。提交前请尽量先 `git pull`，并和组员确认谁在修改哪些场景或资源。

## 添加资源的注意事项

请把项目资源放在 Unity 的 `Assets/` 目录下，例如：

```text
Assets/
Assets/Scenes/
Assets/Prefabs/
Assets/Materials/
Assets/Scripts/
Assets/Models/
Assets/Textures/
Assets/Audio/
```

不要把资源放进：

```text
Library/
Temp/
Obj/
Build/
```

这些目录不会被 Git 正常同步。

## 如果打开项目后资源缺失

可以尝试以下步骤：

1. 确认已经执行过：

```bash
git pull
```

2. 如果使用 Git LFS，执行：

```bash
git lfs pull
```

3. 关闭 Unity，重新用 Unity Hub 打开项目
4. 等待 Unity 重新导入资源

如果仍然缺失，请检查资源是否已经被提交到 `Assets/` 目录中。

## 推荐分工方式

为了减少冲突，建议：

- 同一时间尽量不要多人修改同一个 Scene
- 大型功能使用单独分支开发
- 提交信息写清楚修改内容
- 修改公共 Prefab、Project Settings 前先和组员沟通

## 项目结构说明

```text
VR-Game/
├── Assets/              # 项目主要资源和代码
├── Packages/            # Unity 包依赖配置
├── ProjectSettings/     # Unity 项目设置
├── .gitignore           # Git 忽略规则
└── README.md            # 项目说明
```
