# 测试素材

- `samples/<车辆>/`：演示数据（`cd backend/Rentalink.Api && dotnet run -- --seed-demo` 时复制进去）。两台真实的车：
  - `alphard`（MQN586）、`vellfire`（QYS203）：`photos/` 外观 8 个角度、`docs/` Rego / COF / 仪表盘 / 保养贴纸照片、`tour/` 车内漫游（全景 + 深度 + 位置），都是实拍；
  - `policy.pdf` 是模拟保单（还没有真实保单；虚构的保险公司，每页标了 SIMULATED）。
- `policies/private-use-only.pdf`：只承保私人用途的模拟保单，用来试「不承保出租 → 不能上架」。

模拟保单的生成见 `tools/sample-assets/README.md`。
