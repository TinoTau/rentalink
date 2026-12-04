# Rentalink 技术架构文档

版本：V2  
日期：2026-11-22  
状态：当前架构基线

业务规则见 `PRD.md`，界面见 `FRONTEND_DESIGN.md`，表结构见 `DATABASE_CONTRACT.md`，接口见 `API_CONTRACT.md`。本文只写技术结构，以及每个业务概念由哪段代码负责。结构、接口格式和代码风格与 Trailink 保持一致（两个独立项目，同一种写法）。

---

## 1. 技术栈

后端：

- C# / ASP.NET Core 10 Web API（`net10.0`），SDK 版本由 `global.json` 锁定
- Entity Framework Core 10、Npgsql（PostgreSQL 16）
- Microsoft.AspNetCore.OpenApi（`/openapi/v1.json`）
- SkiaSharp（照片转正、缩小、转 JPEG）、PdfPig（读保单 PDF 文字层）

前端：

- React 19、TypeScript、Vite、React Router
- 接口类型由 `@hey-api/openapi-ts` 从后端 OpenAPI 生成：`npm run api:types`
- three.js（车内漫游：按深度变形的全景网格，`components/WalkViewer`）
- 不用 UI 组件库：样式沿用 V1（Trailink 的白底、Ant Design 蓝、全圆角按钮、卡片圆角 16、内容最宽 720）

全景图像处理：

- Python 3 命令行 `tools/pano/cli.py`（numpy、scipy、Pillow、OpenCV、onnxruntime、telemetry-parser），加 ffmpeg / ffprobe；深度模型（Depth Anything V2 室内版，约 390 MB）第一次用时下载到仓库根目录 `.models/`；去拍摄者用人像分割（U²-Net human seg，约 170 MB）+ 补图（LaMa，约 90 MB），也是第一次用时下载（服务器上在 models 数据卷）
- 由后端像调用 ffmpeg 一样调用，不是网络服务

---

## 2. 架构原则

单体应用：

```text
浏览器（React） → Vite 开发代理 / 反向代理（/api） → ASP.NET Core Web API → PostgreSQL
                                                     ├→ 本地文件目录 App_Data/files/
                                                     ├→ Anthropic Messages API（识图）
                                                     └→ python tools/pano/cli.py（全景拼接、去拍摄者、转正、位置和深度）
```

- 浏览器只和一个后端打交道，所有接口都在 `/api` 下，统一 JSON，错误统一返回 ProblemDetails（`Controllers/ControllerResults.cs`）。
- 车主登录用 Cookie `rentalink.auth`；默认所有接口要登录，租户用的接口显式 `[AllowAnonymous]`。
- 不使用：微服务、消息队列、Redis、CQRS、通用工作流引擎、AI Agent、GraphQL。
- 后端分层：`Controllers`、`Services`（只放有业务逻辑的部分）、`Data`、`Models`、`DTOs`。不为每张表机械创建 Repository / Service / Interface。
- 一个业务概念只有一个权威定义（见第 4 节）；改现有代码，不另开平行的控制器、表或页面。代码风格见根目录 `vibe coding代码规范`。

---

## 3. 项目目录

```text
rentalink/
├── backend/
│   ├── Rentalink.slnx
│   ├── Rentalink.Api/
│   │   ├── Controllers/     每个资源一个控制器
│   │   ├── DTOs/            请求 / 响应结构（Dtos.cs）
│   │   ├── Data/            DbContext、Migrations、演示数据（--seed-demo）
│   │   ├── Models/          EF 实体（Entities.cs）
│   │   ├── Services/        业务逻辑；Recognition/（AI）、Tour/（车内全景）
│   │   └── Program.cs
│   └── Rentalink.Api.Tests/ xUnit 集成测试（连本地 PostgreSQL，AI 用假模型）
├── frontend/src/
│   ├── api/                 接口调用；generated/ 为自动生成的类型，不手改
│   ├── auth/                车主登录状态
│   ├── components/          全景查看器、引导拍照、资料卡片等
│   ├── contract/            4 页合同
│   ├── pages/               租户页面；owner/ 车主页面
│   ├── lib/                 日期、报价检查、漫游转换等纯函数
│   ├── App.tsx              路由的唯一定义
│   └── types.ts             生成类型的别名和纯前端视图模型
├── tools/
│   ├── pano/                车内全景处理命令行（后端调用）
│   └── sample-assets/       生成示例素材的脚本
├── test-assets/             示例素材和测试照片
├── docs/                    六份基线文档
├── docker-compose.yml       只用于本机 PostgreSQL（端口 5434）
├── start-dev.cmd / seed-demo.cmd
└── vibe coding代码规范
```

---

## 4. 业务概念由哪段代码负责

| 概念 | 后端 | 前端 |
|------|------|------|
| 车主账户、登录 | `AuthController`、`Services/AuthSession` | `auth/session.tsx`、`pages/owner/OwnerLoginPage` |
| 车辆展示（租户） | `CarsController`、`Services/CarPresenter` | `pages/CarListPage`、`CarDetailPage` |
| 资料是否有效、能否上架 | `Services/Compliance` | 车主首页提醒、车辆页「上架检查」 |
| 登记资料种类、字段、写到哪里 | `Services/Recognition/DocumentKinds` | `components/DocumentCard` |
| 资料识别 | `Services/Recognition/DocumentReader`、`Services/DocumentIntake` | `DocumentCard` |
| 拍照角度 | `Services/Recognition/PhotoChecker`（`PhotoAngles`） | `components/GuidedCapture`、`CarOutline` |
| 照片检查、保存、重拍替换 | `Services/PhotoIntake` | `GuidedCapture` |
| 交接 | `HandoversController` | `pages/HandoverPage`、`pages/owner/OwnerHandoversPage` |
| 车内全景区域、拍摄方法、检查项、提示文字 | `Services/Tour/TourRules` | `pages/owner/OwnerTourPage` |
| 全景处理流程、选帧、生成漫游 | `Services/Tour/TourProcessing`（队列 `TourQueue`、后台 `TourWorker`） | — |
| 拼接、去拍摄者、转正、位置、深度 | `tools/pano/pano/`（stitch、process、fill、build、level、pose、depth；经 `Services/Tour/PanoTool` 调用） | — |
| 全景 AI 判读 | `Services/Recognition/TourReviewer` | — |
| 车内漫游展示 | 机位存在 `cars.tour_nodes` | `components/WalkViewer` |
| 租赁意向、报价、检查 | `RentalRequestsController`、`RequestRules`、`LicenceReader` | `lib/eligibility.ts`、`pages/IntentPage` |
| 租车申请、租户库 | `RentalRequestsController`、`RentersController` | `pages/owner/OwnerRequest(s)Page`、`OwnerRentersPage` |
| 合同（预览、下载 PDF） | `GET /api/cars/{carId}/requests/{id}`（租客）、`GET /api/owner/requests/{id}`（车主） | `contract/ContractSheets`、`contract/downloadPdf`（html2canvas-pro + jsPDF，用到时才加载）、`pages/ContractPage`、`pages/owner/OwnerContractPage` |
| 文件存储和访问地址 | `Services/AppFileStore`、`CarPresenter`（地址格式） | — |

---

## 4b. 中英双语

- 前端：`src/i18n.tsx`。文字直接写在用的地方 `t('中文', 'English')`，不另建词条文件；语言开关在每页页头（`PageHeader`）。选择存在 localStorage，第一次按浏览器语言。切换时整组路由重新挂载（`<Routes key={lang}>`），接口按新语言重读。
- 接口请求都带 `Accept-Language`（`api/client.ts`）。
- 后端：`UseRequestLocalization`（zh 默认、en）。`Services/Text.cs` 的 `Text.L(中文, English)` 按当前请求取一份；`LocalText` 存两份、展示时取；`LocalizedException` 带两份说明。
- 后台任务（车内全景处理）没有请求语言：阶段、重拍原因、提醒都存代码，错误存 `{zh, en}`，展示时再转成文字（`TourRules`、`CarPresenter`）。
- 车辆内容的英文存在单独的列 / 字段（`rules_en`、`fuel_rule_en`、`color_name_en`、保单要点的 `…En`），`CarPresenter` 按语言取，英文为空退回中文。车主点「翻译成英文」时，`Services/Recognition/CarTranslator` 把表单里中文填的规则、油费规则、包含里程、地点补上英文（只补缺的），返回给前端填进表单，车主检查后再保存；保存时不自动翻译。

---

## 5. AI 识图

- 代码在 `Services/Recognition/`：
  - `IVisionModel` / `AnthropicVisionModel`：调 Anthropic Messages API（`POST /v1/messages`，请求头 `x-api-key`、`anthropic-version: 2023-06-01`），用强制工具调用拿结构化结果。错误转成中文提示（密钥无效、余额不足、繁忙、超时）。与 Trailink 的 `AnthropicDraftModel` 同一写法。
  - `DocumentReader`：一张照片或一份 PDF → 该资料的字段。PDF 有文字层就只交文字（每页标「第 n 页」以便报页码），扫描件原样交 PDF。
  - `PhotoChecker`：照片拍得对不对；正前方顺便读车身颜色，仪表盘读里程、油量、警告灯。
  - `TourReviewer`：一帧车内全景的判读（是否在车里、在哪一排、前挡风方位、拍摄者范围、模糊）。
- 照片先由 `PhotoImage` 转正（EXIF 方向）、缩到长边 1280 再交给模型（约 1,500 token）；存档用长边 2400。
- 配置：`Recognition` 节，`Model`（默认 `claude-haiku-5-5`）、`BaseUrl`（留空用正式地址）、`MaxTokens`、`TimeoutSeconds`；密钥只放环境变量 `Recognition__ApiKey`（本机写在 `.env`，由 `start-dev.cmd` 读入），不进 Git。
- 没有密钥：`GET /api/recognition/status` 返回不可用；资料改为手动填写，照片标「未检查」，车内全景拒绝上传。
- 测试用 `FakeVisionModel` 替换，不请求外部接口。

---

## 6. 车内全景处理

```text
车主上传 .insv（可以一次选多段，逐段上传）
  → TourController 存到 App_Data/files/cars/<车>/tour/<拍摄 id>/source.insv，排队
  → TourWorker（后台，一次一件事）→ TourProcessing.ProcessAsync
      1. python cli.py analyze：读拍摄时间、检查两路鱼眼；按镜头标定拼接、接缝光流对齐；读 IMU 找最稳的 1 秒；
         按重力转水平；取 3 帧 → cand-n.jpg 和 review-n.jpg（红色方位刻度、蓝色俯仰刻度）
         拍摄本身的问题写在 analysis.json 的 problems 里（不抛异常）
      2. 删除 source.insv（只留候选帧，省磁盘）
      3. TourReviewer 判读每个候选 → TourProcessing.Choose 选一帧和区域，或给出重拍原因
      4. 标记 cars.tour_building，排队「生成漫游」
  → TourProcessing.BuildAsync（还有段没处理完就先跳过，最后一段处理完会再排队）：
      所有通过的段 → python cli.py build（去拍摄者、按车身转正、位置、深度）
      → cars.tour_nodes（车头在前）、tour_version + 1、tour_warnings；失败写 tour_error
```

- 配置：`Pano` 节，`Python`（默认 `python`）、`Script`（默认 `../../tools/pano/cli.py`，相对后端目录）。ffmpeg / ffprobe 需在 PATH。
- 后端启动时把上次没处理完的拍摄、没生成完的漫游重新排队。
- Python 出错（找不到 Python、ffmpeg 报错）时这一段标为「处理失败」并显示原因，不影响其他段；生成漫游失败时保留上一版漫游，显示原因。
- 视频上传上限 8 GB（只对这个接口放开）。

---

## 7. 文件

- 全部在 `backend/Rentalink.Api/App_Data/files/` 下，数据库只存相对路径（`AppFileStore`）。
- 目录：`cars/<车>/photos`（登记外观）、`cars/<车>/docs`（登记资料原件）、`cars/<车>/handovers/<交接>`、`cars/<车>/tour/<拍摄>`、`cars/<车>/tour/published`；`owners/<车主>/docs`（TSL）。
- 访问权限按接口区分（见 `API_CONTRACT.md`）：外观照片、保单 PDF、漫游图公开；资料原件只有车主本人；交接照片凭交接链接。
- 同一角度重拍、删除一段拍摄、漫游换版本时删除旧文件。

---

## 8. 本机运行与部署

- 本机：`start-dev.cmd`（Docker 里的 PostgreSQL 5434 → 后端 5180 → 前端 5174，`/api` 由 Vite 代理）。
- 手机测试：同一 Wi-Fi 打开电脑的局域网地址。注意手机上只有 https 才能实时取景，局域网 http 下引导拍照改用系统相机。
- 部署（待做）：同 Trailink，Caddy 提供静态文件和 https、反向代理 `/api`。服务器需要 .NET 10 运行时、PostgreSQL、Python 3 和 ffmpeg。

---

## 9. 测试

- `cd backend && dotnet test`：连 `appsettings.json` 里的本机库，会写入测试数据（每个测试自己注册车主、建车）。
- AI 用 `FakeVisionModel`；全景处理的后台任务在测试里不启动，选帧和提示逻辑用单元测试覆盖。
- 前端：`npm run build`（含类型检查）。
