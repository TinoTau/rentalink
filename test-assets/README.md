# 测试素材

给还没做的功能准备的测试文件，都是生成的示意图，标了 SAMPLE · TEST ONLY。

- `registration/<车辆>/`：车主登记拍照识别用。`1-plate` 车牌、`2-rego-label` / `2-wof-label` 车窗标签、`3-dashboard` 仪表盘（里程、油量）、`4-door-placard` 门框铭牌（VIN、座位数、胎压）。图上的数据和 `frontend/src/data/sampleCars.ts` 一致，可以用来核对识别结果。
- `policies/private-use-only.pdf`：只承保私人用途的保单，用来测试「不承保出租 → 不能上架」。

重新生成见 `tools/sample-assets/README.md`。
