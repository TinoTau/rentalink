# Rentalink

新西兰南岛私人车辆自驾出租信息站。展示车主本人和朋友的车，帮租客选车、填写租赁意向，生成可打印的租赁合同，带到车主处当面签约取车。

网站不收款、不做电子签约，只限南岛自驾，不做有偿载客。

## 文档

| 文档 | 内容 |
|------|------|
| `docs/PRD.md` | 业务规则：定位、合规前提、租客端、车主端、AI、隐私、不做什么 |
| `docs/DEVELOPMENT_PLAN.md` | 进度和待办 |

## 当前状态

V1 是纯前端原型，数据来自 `frontend/src/data/sampleCars.ts`（示例数据）。AI 选车用关键词规则模拟，「提交意向给车主」暂时只有提示。

示例照片、车内全景、保单 PDF 在 `frontend/public/samples/`，车主登记的测试照片在 `test-assets/`，都是 `tools/sample-assets/` 的脚本生成的。

车内漫游由 `media-service/`（Python）生成：车主在「车辆页 → 上传车内全景视频」上传 Insta360 的 `.insv`，后台自动拼接、转水平、AI 选机位、修图。详见 `media-service/README.md`。

## 技术栈

- 前端：React 19、TypeScript、Vite（和 Trailink 一致）；车内全景用 Photo Sphere Viewer
- 后端（计划）：ASP.NET Core 10、PostgreSQL 16

## 本机启动

需要 Node.js LTS；车内漫游还需要 Python 3.11+ 和 ffmpeg。

直接双击仓库根目录的 `start-dev.cmd`：会打开一个窗口运行 media-service，再启动网页。手动启动：

```powershell
cd media-service; python -m pip install -r requirements.txt; python -m uvicorn app.main:app --host 127.0.0.1 --port 8010
cd frontend; npm install; npm run dev
```

电脑浏览器打开 http://localhost:5174 。

### 在手机上打开

1. 手机和电脑连同一个 Wi-Fi。
2. `npm run dev` 启动后，终端里会显示一行 `Network: http://192.168.x.x:5174/`，在手机浏览器（Safari / Chrome）里打开这个地址。
3. 第一次启动时 Windows 会弹出防火墙提示，勾选「专用网络」并允许。没弹或打不开，就在「Windows Defender 防火墙 → 允许应用通过防火墙」里允许 Node.js。

打包：

```powershell
npm run build
```

## 目录

```
frontend/src/
  data/sampleCars.ts     示例车主和车辆
  types.ts               业务模型
  intentDrafts.tsx       租赁意向草稿（只在内存里，刷新清空）
  lib/                   报价、资格检查、日期、地点、AI 选车
  pages/                 车辆列表、详情、意向、合同
  contract/              4 页 A4 合同
  components/            页头、车辆示意图、AI 选车弹框、提示条
  styles/                全局样式、合同和打印样式
frontend/public/samples/ 示例照片、全景、保单（SAMPLE）
media-service/           车内漫游后台：上传、拼接、转水平、AI 选机位、修图
test-assets/             车主登记拍照识别的测试照片、私人用途保单
tools/sample-assets/     生成上面两类示例素材的脚本
tools/pano-tour/         车内漫游的命令行版（调试用）
```
