# Rentalink API 契约

版本：V2  
日期：2026-11-22

统一前缀：`/api`。统一使用 JSON（上传用 multipart，字段名 `file`）。  
错误响应采用 ASP.NET Core ProblemDetails，前端显示 `detail`（中文）。  
默认需要登录 Cookie `rentalink.auth`（车主）；标「公开」的接口不用登录。  
前端类型由 `/openapi/v1.json` 生成到 `frontend/src/api/generated/`（`npm run api:types`），不手写第二套 DTO。  
数字只按数字收发；日期 `YYYY-MM-DD`，时间 ISO 8601 带时区。  
**语言**：前端每个请求都带 `Accept-Language: zh` 或 `en`（语言开关）。后端返回的提示和错误（ProblemDetails 的 detail、上架检查、重拍原因、资料种类和字段名、拍照角度、漫游机位名称）以及车辆的可翻译内容（规则、油费规则、颜色、保单要点）按这个语言给；英文内容为空时给中文。不带时为中文。

---

## 0. 健康检查、AI 状态

```http
GET /api/health                公开 → { status, ai（AI 识别开没开）, model }
GET /api/recognition/status    公开 → { enabled, model }
```

## 1. 车主账户

```http
POST /api/auth/register   公开 { username, password, name, inviteCode? }
POST /api/auth/login      公开 { username, password }
POST /api/auth/logout
GET  /api/auth/me         没登录 401
PUT  /api/auth/profile    { name, fullName, tradingName, address, phone, email }
```

- 成功返回 `SessionUserDto`：id、username、name、fullName、tradingName、address、phone、email、tslNumber、tslExpiry。
- 配置了 `Auth:InviteCode` 时注册必须带对邀请码。用户名 3–50 字符（忽略大小写不重复），密码至少 8 位。
- TSL 编号和到期日不能在这里改，只能拍 TSL 证书确认（见第 3 节）。

## 2. 车辆（租户看到的，公开）

```http
GET /api/cars                                 → CarDto[]，只含可见的车，按日租金排序
GET /api/cars/{carId}                         → CarDto；不可见的车 404
GET /api/cars/{carId}/photos/{photoId}/file   登记外观照片（只给当前展示的）
GET /api/cars/{carId}/policy                  保单原件
GET /api/cars/{carId}/tour/{nodeId}?v=        漫游机位全景图（地址带版本号，长期缓存）
GET /api/cars/{carId}/tour/{nodeId}/depth?v=  机位深度图（PNG，毫米：红 = 高 8 位，绿 = 低 8 位）
GET /api/cars/{carId}/spin/{size}/{index}?v=   车外 360 的第 index 张（size：full 长边 1280 / small 长边 640；地址带版本号，长期缓存）
```

`CarDto`：基本参数、价格规则、`kmIncluded {zh, en}`、`pickups / returns [{zh, en, fee}]`、`rules[]`、`insurance`（含 `pdf`：保单是 PDF 时为地址，否则 null；`pages`）、`photos[]`（8 个外观角度，按角度顺序，不含仪表盘）、`tour[]`（机位：id、label、src、depth（深度图地址，旧数据为 null）、position [x 右, y 下, z 前]、lowLight、personYaw（拍摄者在全景里的方位角，度，车头 0、右为正；没有为 null），车头在前）、`tourVersion`、`spin`（车外 360：version、frames、width、height、dragLeftNext（往左拖是下一张）；还没有为 null）、`owner`（合同用：name、fullName、tradingName、tsl、address、phone、email）、`papers`（regoExpiry、wofExpiry、fitnessType（WOF / COF / null）、odometerKm、odometerReadOn、tslExpiry：车辆证照，租户页显示；保单到期日在 insurance.expiry）。

## 3. 车主：车辆和登记资料

```http
GET  /api/owner/guide                       资料种类、拍照角度、AI 是否可用
GET  /api/owner/cars                        → OwnerCarSummaryDto[]：id、name、plate、listed、visible、compliance[]、cover（缩略图地址，正前方外观照，没有为 null）、photos（外观照片角度数）、tourSpots（车内全景机位数）
POST /api/owner/cars                        { id, name } → OwnerCarDto
GET  /api/owner/cars/{carId}                → OwnerCarDto
PUT  /api/owner/cars/{carId}                CarInputDto → OwnerCarDto
POST /api/owner/cars/{carId}/translate      CarInputDto → CarInputDto（补好英文，不保存）

POST /api/owner/cars/{carId}/documents/{kind}   车辆资料（file）→ DocumentDto
POST /api/owner/documents/{kind}                车主本人资料（tsl）→ DocumentDto
GET  /api/owner/documents                       车主本人资料，每种最新一次
PUT  /api/owner/documents/{documentId}/confirm  { fields: {key: value|null} } → DocumentDto
GET  /api/owner/documents/{documentId}/file     原件，只有本人
```

- 别人的车、不存在的车一律 404。
- `OwnerCarDto`：`car`（同 CarDto）、`input`（可编辑字段，供表单回填）、`listed`、`visible`、`compliance[]`、`documents[]`（每种最新一次）、`listingPhotos[]`。
- `compliance[]`：`{ key, label, state, expiry, detail }`，state 为 ok / soon / expired / missing（规则见 PRD 7.3）。key 为 service（保养）的只是提醒，不影响 `visible`。
- `CarInputDto`：车名、车型、座位、行李、燃料、变速箱、驱动、颜色、年份、价格规则、地点、规则、雪链、道路救援、`listed`，以及英文的 `rulesEn`、`fuelRuleEn`。上架时至少要有一个取车地点。车牌、到期日、保单等不在这里。
- 保存时不翻译，照收到的内容保存。
- `translate`：车主点「翻译成英文」时调用。把表单里中文填的车主规则（条数对不上或还带中文）、油费规则、包含里程、取车 / 还车地点（英文为空、和中文一样或还带中文）补上英文，返回整张表单，不写数据库；一次一个 AI 调用，没有要翻译的就不调用。没有配置 AI 或翻译失败时 400。
- 资料上传：照片 jpg / png / webp（转正后存 JPEG），保单和 TSL 也收 PDF；15 MB 以内。
  - 有 AI：status = recognized，`fields` 为 AI 读出的值（看不太清的按最可能的读数填上）。`error` 给车主看：哪几项是猜的请核对、哪几项必填却没读出来（请重拍或手动填写）、拍的不是这份资料；都读清楚了为 null。
  - 没有 AI 或 AI 出错：status = manual，`fields` 全空，`error` 说明原因。
- 资料种类（`kinds[].fields[]`）：`{ key, label, type, needed }`，needed 为必填项。
- 确认：必填项空着 400（「请填写：…」）；按字段类型解析（date 为 `YYYY-MM-DD`；int / money 可带逗号和 $；bool 为 true / false；lines 一行一条），格式不对 400 并指出哪一项。确认保单时把原件记为 `cars.policy_path`。

## 4. 车主：登记外观照片

```http
POST /api/owner/cars/{carId}/photos/{angle}   file → CarPhotoDto
```

- angle 为 8 个外观角度之一（不收 dashboard）。同角度重拍替换旧照片。
- `CarPhotoDto`：id、stage、angle、label、src、verdict（pass / retake / unchecked）、reason、readings、createdAt。
- 正前方通过检查时，如果车身颜色还没填，写入 AI 读出的颜色。

## 5. 交接

```http
POST /api/owner/cars/{carId}/handovers        { renterName } → HandoverDto
GET  /api/owner/cars/{carId}/handovers        → HandoverDto[]，新的在前
GET  /api/handovers/{handoverId}              公开 → HandoverDto
POST /api/handovers/{handoverId}/photos/{stage}/{angle}   公开，stage 为 pickup / return，file → CarPhotoDto
GET  /api/handovers/{handoverId}/photos/{photoId}/file    公开
```

- `HandoverDto`：id、carId、carName、plate、renterName、createdAt、pickup[]、return[]（每个角度最新一张）、angles[]（8 个外观角度 + dashboard）、aiEnabled。
- 仪表盘照片的 `readings`：odometerKm（数字）、fuel（显示用，如 3/4）、fuelEighths（0–8，E 到 F 的第几格，对照时算差）、rangeKm（续航，可能为空）、warnings。里程或油量读不出来时 verdict = retake。
- 车外照片的检查由程序根据 AI 描述的位置（哪一端朝镜头、车头和车尾各在画面哪三分之一、能否看到侧面、车的边框、歪没歪、清晰、亮度）推出角度和重拍提示。正前方那张同时读车身颜色（名称和色值，写到车辆上）。
- 交接时确认油量：`PUT /api/handovers/{handoverId}/photos/{photoId}/fuel { eighths }`（0–8，只能是仪表盘照片）→ CarPhotoDto；readings 里 fuelEighths / fuel 改成确认的值，fuelConfirmed = "true"。
- `HandoverDto` 带 `carType`，前端用来选取景轮廓。

## 5b. 租车申请（租户不登录）和租户库

租户（不登录，按 IP 限次数，超过返回 429）：
- `POST /api/cars/{carId}/requests/licence`（multipart：1–4 个文件，字段名随意（前端用 files），照片 JPG/PNG/WebP 或 PDF，各 15 MB 以内；车要在架上）→ LicenceUploadDto：`id`、`secret`（提交时带上）、`licence`（LicenceReading：isLicence、fullName、surname、givenNames、nativeName、number、cardVersion、country、state、dob、issued、firstIssued、expiry（yyyy-MM-dd）、datesAsWritten、classes[]、conditions、english、translationIncluded、translationRef、bothSides、problems[]（not_licence / front_missing / back_missing / blurry / glare / cropped））、`problems`（文字）、`error`（AI 没开或出错的说明）。AI 没开时也建草稿、存照片。
- `POST /api/cars/{carId}/requests/{id}/submit { secret, intent }` → RequestSubmittedDto：`id`、`reference`（R-XXXXX）、`checks[]`（code、level ok/warn/bad、text）。secret 不对 404；已提交 409；必填没填、没勾自驾或同意、地点不在选项里、规则不符合（照片相关的除外）400。intent 字段同前端 IntentDraft（日期 yyyy-MM-dd、时间 HH:mm，另有 consent）。
- `POST /api/cars/{carId}/requests/{id}/cancel`（请求头 `X-Request-Secret`）：租户取消。草稿（没提交）连驾照文件删除 → 204；新申请、已接受（还没开始交车）改成 `withdrawn` → RenterRequestViewDto；其他状态或已开始交车 409；secret 不对 404。限流同提交（每 IP 每小时 10 次）。
- `POST /api/cars/{carId}/requests/{id}/contract-downloaded`（请求头 `X-Request-Secret`）→ 204：租户下载或打印了合同，这次租赁进入车主的登记簿（只记第一次；草稿、婉拒、取消的不记）。secret 不对 404。

车主（自己车的申请）：
- `POST /api/owner/requests/{id}/contract-downloaded` → 204：车主下载或打印了合同，同上。
- `PUT /api/owner/register/{id}/note` body `{note}`（最多 40 字，空白删除）→ HireRegisterRowDto：车主给登记簿一行写备注；没录入登记簿的 404。
- `GET /api/owner/register` → HireRegisterDto：车辆与租户登记簿（Operator Licensing Rule 2017 第 4.1 条）。`operatorName`（全名，有商号时加括号）、`tslNumber`、`rows[]`（requestId、reference、status、statusText、make、model、plate、startDate、startTime、hirerName、hirerAddress、returnDate、returnTime、returned、note）。合同下载过的申请都在（登记簿记录租户意愿，录入后租户取消、车主婉拒或取消也不删，前端在最后一格写明原因），按取车时间排序；还车时间有还车照片按最后一张（新西兰时间），否则按计划（returned = false）。前端照 docs/register-template.png 画成 A4 横放、每页 10 行，可下载 PDF、打印。
- `GET /api/owner/requests` → RentalRequestSummaryDto[]（id、reference、carId、carName、status、statusText、hirerName、start、end、days、total、submittedAt、worst、renterLevel）。status：new / accepted / declined / completed / no_show / cancelled（车主取消）/ withdrawn（租户取消）。
- `GET /api/cars/{carId}/requests/{id}`（请求头 `X-Request-Secret`）→ RenterRequestViewDto：id、reference、status、statusText、intent、translation（附了翻译时是编号，没附 null）、longTerm（驾照没有到期日）。租客重新打开合同用，不含驾照文件。

- `GET /api/owner/requests/{id}` → RentalRequestDto：summary、intent、licence、licenceError、licenceProblems、licenceFiles[]（url、pdf）、checks、ownerNote、renter（RenterSummaryDto，已关联的，或按驾照 / 姓名 + 生日找到的）、renterLinked、handoverId、recorded、renterMatch（licence / name_dob）、renterMatchNote、possibleRenters[]（{renter, why: phone / email, text}：电话或邮箱一样但姓名或生日不同，可能是同一个人）。
- `PUT /api/owner/requests/{id}/status { status, note? }`：new → accepted / declined；accepted → completed / no_show / cancelled / declined；declined、cancelled → accepted。接受时建立或更新租户；no_show 自动记一条。
- `POST /api/owner/requests/{id}/handover`（已接受的）→ 建交接（租户姓名取主驾驶人），返回 RentalRequestDto（handoverId）。
- `GET /api/owner/requests/{id}/licence/{index}` → 驾照文件（照片或 PDF，index 从 0 起；private, no-store）。

租户库（所有车主共享）：
- `GET /api/owner/renters` → RenterSummaryDto[]（id、fullName、licenceCountry、licenceNumber、level ok/warn/bad/none、levelText、reasons[]、rentals、lastRecordAt）。
- `GET /api/owner/renters/{id}` → RenterDto：summary、dob、licenceExpiry、phone、email、address、licences[]（country、number、expiry）、requests[]（mine：是不是自己车的）、records[]（RenterRecordDto：kind rental / no_show / note、carName、ownerName、mine、requestReference、onTime、damage none/minor/major、fuelOk、cleanOk、payment ok/late/unpaid、fines none/paid/unpaid、rating 1–5、note、createdAt）。
- `POST /api/owner/renters/{id}/records`（NewRenterRecordDto：kind、carId（自己的车）、requestId?、上面的各项、note）→ RenterDto。带 requestId 且是 rental 时，已接受的申请标为已完成；同一次租车只能记一次（409）。
- `DELETE /api/owner/renters/{id}/records/{recordId}`（只能删自己记的，403）→ RenterDto。

## 6. 车主：车内全景

```http
GET    /api/owner/cars/{carId}/spin                  → SpinStateDto：spin（同 CarDto.spin）、building、warnings[]（已翻译）、error、guide[]（拍摄要求）、minFrames、maxFrames
POST   /api/owner/cars/{carId}/spin                  multipart：frames（24–400 张 JPEG，每张 ≤ 3 MB，按上传顺序就是视频里的时间顺序）。浏览器在本地从视频里抽帧，视频本身不上传。后台（tools/pano spin）找回到起点的一帧、按移动量挑出等角度的 72 张、防抖，发布新版本并删掉上传的帧和旧版本 → SpinStateDto（building = true）；正在处理时 409
DELETE /api/owner/cars/{carId}/spin                  删除车外 360 → SpinStateDto
GET    /api/owner/cars/{carId}/tour                  → TourStateDto
POST   /api/owner/cars/{carId}/tour                  file（.insv，最大 8 GB），一次一段 → TourStateDto
PUT    /api/owner/cars/{carId}/tour/{captureId}/zone { zone } → TourStateDto   AI 认错位置时车主改正，改完重新生成
DELETE /api/owner/cars/{carId}/tour/{captureId}      → TourStateDto
```

- 改位置：zone 只能是 front_seats / second_row / third_row（`TourStateDto.zones[]` 给出选项和名称）；拍摄没通过或还在处理时 409。

- `TourStateDto`：`captures[]`（按上传时间）、`guide[]`（拍摄方法，当前语言）、`nodes[]`（同 CarDto.tour）、`version`、`warnings[]`（{text, action: `reshoot` 需要补拍 / `check` 请看一眼 / `fix` 请在列表里改位置, nodeId, yaw}：nodeId 和 yaw 是相关机位和拍摄者所在方向（度，车头 0、右为正），给「查看」用）、`busy`（有视频在排队或处理）、`building`（正在生成漫游）、`error`（上次生成失败的原因）、`aiEnabled`、`zones[]`（{key, label}，改位置的选项）。capture 带 `zone`（名称）和 `zoneKey`（代码）。
- `capture`：id、fileName、status（queued / processing / done / failed）、stage、verdict（pass / retake）、zone（通过时 AI 认出的位置，如「前排」）、problems[{code, message}]、capturedAt、error、createdAt。
- 上传：没有配置 AI 时 400；不是 `.insv` 时 400。上传成功即排队处理；所有段处理完后自动生成漫游。前端在 `busy` 或 `building` 时每 4 秒刷新一次。
- 删除：这一段正在处理时 409；删除后重新生成漫游。
