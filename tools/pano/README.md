# 车内全景处理

后端（`Rentalink.Api` 的 `Services/Tour/PanoTool`）调用的命令行，只做图像和 IMU 计算；AI 判读、选帧、数据库都在后端。

```powershell
pip install -r requirements.txt     # 另需 ffmpeg / ffprobe 在 PATH
python cli.py analyze <source.insv> <工作目录>
python cli.py build < request.json
```

- `analyze`（每段视频一次，约 1 分钟）：读拍摄时间 → 检查是不是 Insta360 原始文件（两路鱼眼）→ 读陀螺仪和加速度计，找最稳的 1 秒 → 检查镜头是否朝左右 → 用相机写在文件尾部的镜头标定拼接，接缝处按光流对齐（`pano/stitch.py`）→ 按重力转水平 → 取 3 帧（`cand-n.jpg`、给 AI 看的 `review-n.jpg`：红色竖线标方位角、蓝色横线标俯仰角）→ `analysis.json`。拍摄问题写在 `problems`：`not_insv`、`no_steady`、`lens_vertical`。
- `build`（一辆车一次，5 段约 5–10 分钟）：`{items: [{id, image, windscreenYaw, person, zone}], outDir, suffix}`
  1. 两两找同名点，求相对旋转（`pose.py`，RANSAC 换 4 个随机种子取内点最多的）。
     核对每段在哪一排（`build.assign_rows`）：AI 逐段判的排常差一排；左右互为同名点最多（≥ 250 对、且是次多的 1.5 倍）的两段配成同一排，
     同一侧的段不能同排，满足的分法里取 AI 几帧票数（`zoneVotes`）之和最大的；车主改过的（`zoneFixed`）不动。改了记 `zone_moved:<id>`，分不出记 `zone_conflict:<id>`。
  2. 按车身线条（车顶边、车窗沿、门框、立柱）转正（`level.py`）；线条少的那段用相邻一段换算再微调。
  3. 去掉拍摄者（`erase.py`）：以拍摄者为中心切透视图，人像分割（U²-Net human seg）找出车窗外的人，只把人那一块用 LaMa 按周围补上，再贴回全景。从尾门拍、人太大（占透视图 30% 以上）的不补，提醒车主补拍。两个模型第一次用时下载到 `.models/`（或 `RENTALINK_MODELS`）。几段之间轻微统一亮度和白平衡（`color.py`）。
  4. 旋转已知后两两求平移方向，合成每段在车里的位置；AI 给的区域用来筛掉不合理的方向。
  5. 每段估深度（Depth Anything V2 室内版，ONNX，约 390 MB，第一次用时下载到仓库根目录 `.models/`），并用深度定位置的尺度（`depth.py`）。
  输出每段：转正的全景 `<id>-<suffix>.jpg`、深度图 `<id>-<suffix>-depth.png`（毫米，红 = 高 8 位、绿 = 低 8 位）；打印 `{nodes: [{id, file, depth, position, method, zone, personYaw}], warnings}`，位置是 x 右、y 下、z 前；method 是 `erased`（车窗外的拍摄者用人像分割找出来、按周围补掉了）/ `none`（人太大没补）/ null（画面里没有拍摄者）；personYaw 是拍摄者在转正后全景里的方位角（度，车头 0、右为正），车主页「查看」用它转到那个方向。warnings：`erased:<id>`（补过，请车主看一眼）、`person_left:<id>`（人太大没补，需要补拍）、`unplaced:<id>`（和别的段对不上，位置是估的）。

坐标约定：等距柱状图 x 右、y 下、z 前（和 ffmpeg v360 一致）。
