# Rentalink

新西兰南岛私人车辆自驾出租信息站。展示车主本人和朋友的车，帮租客选车、拍驾照、填写并提交租赁意向（AI 读驾照、整理要点给车主），生成可打印的租赁合同，带到车主处当面签约取车；车主之间共享租户库，记录每次用车情况、判断租户是否可靠。

网站不收款、不做电子签约，只限南岛自驾，不做有偿载客。中英双语，每页右上角切换。车主拍照登记车辆资料（AI 识别后核对），用 Insta360 X5 拍车内全景，取车、还车时引导拍照留档。

## 文档

| 文档 | 内容 |
|------|------|
| `docs/PRD.md` | 业务规则：定位、合规、租客端、车主端、AI、隐私、不做什么 |
| `docs/ARCHITECTURE.md` | 技术结构、代码分工、AI 和全景处理流程 |
| `docs/DATABASE_CONTRACT.md` | 表结构 |
| `docs/API_CONTRACT.md` | 接口 |
| `docs/FRONTEND_DESIGN.md` | 页面和交互 |
| `docs/DEVELOPMENT_PLAN.md` | 进度和待办 |
| `docs/DEPLOY.md` | 部署到 Vultr（Docker：数据库、API、Caddy 自动 HTTPS）、备份、更新 |
| `vibe coding代码规范` | 代码规范（与 Trailink 相同） |

## 技术栈

- 后端：ASP.NET Core 10、EF Core 10、PostgreSQL 16（和 Trailink 一致）
- 前端：React 19、TypeScript、Vite；车内漫游用 three.js
- 车内全景处理：Python 3 + ffmpeg（`tools/pano/`，由后端调用）；深度模型（约 390 MB）和补全模型（约 90 MB）第一次生成漫游时自动下载到 `.models/`
- AI：Claude Haiku 5.5（Anthropic API）

## 环境要求

- .NET SDK 10（`global.json` 锁定）
- Node.js LTS
- Docker Desktop（本机 PostgreSQL，端口 5434，不和 Trailink 的 5432 冲突）
- 车内全景：Python 3.11+、ffmpeg（`winget install Gyan.FFmpeg`）

## 本机启动

1. 复制 `.env.example` 为 `.env`，填上 `Recognition__ApiKey`（Anthropic 密钥）。不填也能跑：资料改为手动填写，照片不检查，车内全景不能处理。API 启动时自己读仓库根目录的 `.env`（不管用 start-dev.cmd、dotnet run 还是 IDE 启动；已设的环境变量优先），API 窗口第一屏会写 `AI recognition is ON / OFF`，也可以打开 http://localhost:5180/api/health 看 `ai`。
2. 双击 `start-dev.cmd`：启动数据库 → 另开一个窗口跑后端 → 启动网页。
3. 第一次用：先关掉后端窗口，双击 `seed-demo.cmd` 写入演示数据（车主 `tino`，密码 `Passw0rd!`），再重新运行 `start-dev.cmd`。两台车都是真车，外观 8 张、证照、车内漫游都是实拍，车辆信息按证照填写：
   - `alphard`（Toyota Alphard V6，MQN586）
   - `vellfire`（Toyota Vellfire，QYS203）
   - 租金 $150/天，押金两天租金，最少 3 天，提前 7 天免费取消，公里数不限，冬天不提供雪链，道路救援用 AA；保险是模拟的（虚构的保险公司，保单 PDF 标了 SIMULATED），有了真实保单再换。保养贴纸故意留在「待确认」，演示看不清时的提示。
   - 车主本人资料（全名、电话、邮箱、地址、TSL 编号和证书、取还车地址）放在 `test-assets/private/`（`owner.json`、`tsl.pdf`），**不提交**：仓库是公开的。没有这个目录时用占位资料。

手动启动：

```powershell
docker compose up -d postgres
cd backend\Rentalink.Api
dotnet run --launch-profile http          # 后端 http://localhost:5180，启动时自动升级数据库结构
# 另开终端
cd frontend
npm install
npm run dev                                # 网页 http://localhost:5174（/api 代理到后端）
```

- 健康检查：`http://localhost:5180/api/health`
- OpenAPI：`http://localhost:5180/openapi/v1.json`
- 改了接口后重新生成前端类型：`npm run api:types`（后端需在运行）
- 改了表结构后新建迁移：`cd backend && dotnet tool restore && dotnet ef migrations add <名称> --project Rentalink.Api --output-dir Data/Migrations`；后端下次启动时自动执行

### 在手机上打开

1. 手机和电脑连同一个 Wi-Fi。
2. `npm run dev` 启动后，终端里会显示 `Network: http://192.168.x.x:5174/`，在手机浏览器里打开。
3. Windows 防火墙提示时勾选「专用网络」并允许 Node.js。
4. 局域网是 http，手机浏览器不允许网页直接开摄像头：引导拍照会改为先看示意轮廓、再打开系统相机拍。部署成 https 后才有实时取景虚线框。

## 测试与检查

```powershell
cd backend
dotnet test

cd ../frontend
npm run build
```

后端测试用同一台数据库上单独的 `rentalink_test` 库（第一次运行时自动创建），上传的文件放在临时目录，不会在网站数据里留下测试车主和「测试车」。AI 在测试里用假模型，不花钱。

## 目录

```
backend/Rentalink.Api/      后端：Controllers、Services（Recognition = AI，Tour = 车内全景）、Data、Models、DTOs
backend/Rentalink.Api.Tests 集成测试
frontend/src/               前端：api（generated 为自动生成）、pages（owner = 车主页面）、components、contract、lib
tools/pano/                 车内全景处理命令行（拼接、去拍摄者、按车身转正、位置和深度）
tools/sample-assets/        生成示例素材的脚本
test-assets/                演示数据：两台车的实拍照片、证照、车内漫游和模拟保单
```
