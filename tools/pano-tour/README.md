# 车内漫游：命令行工具

平时不用它：车主在网页「车辆页 → 上传车内全景视频」上传 `.insv`，media-service 会在后台自动处理（见 `media-service/README.md`）。
这个工具和后台用的是同一套代码，用来调试或离线处理一段视频。

```powershell
python tools/pano-tour/make_tour.py auto   D:\path\VID_xxx_00_352.insv out
python tools/pano-tour/make_tour.py manual D:\path\VID_xxx_00_352.insv out third_row=4.05:-146 second_row=1.05:-165 front_seats=2.05:180
```

手动模式的 `名称=秒:前挡风方位`：方位先填 0 跑一遍，在输出图里找前挡风中心的方位角（-180..180）再填。
