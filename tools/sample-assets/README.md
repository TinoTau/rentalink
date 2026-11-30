# 模拟保单生成脚本

车主还没有真实保单时，用 `make_policies.py` 生成模拟保单（虚构的保险公司和条款，每页都标了 SIMULATED），给演示数据用。

| 脚本 | 生成 | 输出 |
|------|------|------|
| `make_policies.py` | alphard、vellfire 的 8 页模拟保单；另有一份只承保私人用途的保单 | `test-assets/samples/<车辆>/policy.pdf`、`test-assets/policies/` |

演示数据（`dotnet run -- --seed-demo`）从 `test-assets/samples/` 复制。车辆照片、证照和车内全景是实拍的，不由脚本生成。

## 重新生成

```powershell
pip install reportlab
cd tools/sample-assets
python make_policies.py ../../test-assets/samples ../../test-assets
```
