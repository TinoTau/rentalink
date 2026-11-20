# Rentalink 媒体服务（media-service）

车主上传 Insta360 全景视频后，后台自动生成「车内漫游」：

1. **拼接**：把 `.insv` 里前后两个鱼眼拼成 2:1 全景视频（ffmpeg）。
2. **转水平**：读取相机里的加速度计和陀螺仪，算出每一帧的重力方向，把画面转正（车顶朝上、竖线竖直）。手在明显加速的时刻算不准，直接跳过。
3. **AI 判读**：每 0.25 秒取一帧交给视觉模型，判断在车里哪个位置、前挡风在哪个方向、有没有人或手挡住、是否模糊、看起来是否水平（配置见仓库根目录 `.env.example`）。
4. **选机位**：所有上传（第一次拍摄 + 补拍）放在一起，每个位置（后备箱 / 第三排 / 第二排 / 前排）选一帧：遮挡最少 → 曝光正常 → 补拍优先 → 最稳。前挡风转到正前方。
5. **自动修图**：白平衡、亮度、对比度向这台车曝光最好的画面看齐，几个位置看起来一致；补拍时光线变了也会拉回来。原片太暗的位置会提示车主补拍。
6. **发布**：生成 `tour.json` 和各机位图片，车辆详情页直接读取。

## 启动

需要 Python 3.11+、ffmpeg（含 ffprobe）在 PATH 里。Windows 装 ffmpeg：`winget install Gyan.FFmpeg`。

```powershell
cd media-service
python -m pip install -r requirements.txt
python -m uvicorn app.main:app --host 127.0.0.1 --port 8010
```

前端开发服务器把 `/api/tour` 和 `/media` 代理到这里；或直接双击仓库根目录的 `start-dev.cmd`，两个服务一起启动。

## 接口

| 方法 | 路径 | 说明 |
|------|------|------|
| GET | `/api/tour/{车辆}` | 漫游（机位、图片、还缺的位置）、每个上传的处理进度 |
| POST | `/api/tour/{车辆}/uploads` | 上传 `.insv`（表单字段 `file`），自动排队处理 |
| DELETE | `/api/tour/{车辆}/uploads/{上传}` | 删除一个上传，重新生成漫游 |
| GET | `/media/{车辆}/tour/{图片}` | 生成的机位图片（原始上传不对外） |

## 存储

`media-service/storage/`（不提交 git）：

```
cars/<车辆>/uploads/<上传>/  source.insv、stitched.mp4、ai_results.json（AI 结果缓存）、candidates.json、meta.json
cars/<车辆>/tour/           <位置>-v<版本>.jpg、tour.json
```

## 还没做

- 车主登录：现在谁都能上传，正式上线前要加车主身份校验。
- 原始视频较大（每分钟约 1 GB），网络不好时需要断点续传。
- 测试 AI 判读不调用接口：`RENTALINK_AI_PROVIDER=replay` + `RENTALINK_AI_REPLAY=答案文件.json`。
