# 示例素材生成脚本

没有实拍照片、全景和真实保单时，用这些脚本生成测试素材。生成的文件每张 / 每页都标了 SAMPLE。

| 脚本 | 生成 | 输出 |
|------|------|------|
| `make_photos.py` | 车辆外观示意图（正面、侧面、尾部）；车主登记测试照片（车牌、rego 标签、WOF 标签、仪表盘、门框铭牌） | `frontend/public/samples/<车辆>/photo-*.jpg`、`test-assets/registration/<车辆>/` |
| `make_panoramas.py` | 车内全景（2:1 等距柱状投影，4096×2048） | `frontend/public/samples/<车辆>/pano-*.jpg` |
| `make_policies.py` | 8 页示例保单 PDF；另有一份只承保私人用途的保单 | `frontend/public/samples/<车辆>/policy.pdf`、`test-assets/policies/` |

拿到真实素材后，直接替换同名文件即可，不用改代码。Insta360 X5 全景在 Insta360 App 里导出 2:1 的全景照片（JPG）。

## 重新生成

```powershell
pip install numpy pillow reportlab playwright
python -m playwright install chromium
cd tools/sample-assets
python make_photos.py ../../frontend/public/samples ../../test-assets/registration
python make_panoramas.py ../../frontend/public/samples
python make_policies.py ../../frontend/public/samples ../../test-assets
```
