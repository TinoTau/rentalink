# Rentalink 数据库契约

版本：V2  
日期：2026-11-22  
数据库：PostgreSQL 16（本机 Docker，端口 5434，库 / 用户 / 密码都是 `rentalink`）  
迁移：EF Core Migrations（`backend/Rentalink.Api/Data/Migrations/`）

表：`users`、`cars`、`car_documents`、`car_photos`、`handovers`、`tour_captures`。列名一律 snake_case。
只整体读写的结构（地点、规则、保单要点、漫游机位）存成 jsonb，不拆表。文件只存相对路径（相对 `App_Data/`）。

---

## 1. users（车主）

```text
id             UUID PRIMARY KEY
username       VARCHAR(50) NOT NULL UNIQUE
password_hash  TEXT NOT NULL            PBKDF2（同 Trailink）
name           VARCHAR(100) NOT NULL    页面上显示的称呼
full_name      TEXT NOT NULL            合同第 1 节：法定全名
trading_name   TEXT NOT NULL
address        TEXT NOT NULL
phone          TEXT NOT NULL
email          TEXT NOT NULL
tsl_number     TEXT NOT NULL            只由 TSL 证书识别确认后写入
tsl_expiry     DATE NULL
created_at     TIMESTAMPTZ NOT NULL
```

租户不建账户。

## 2. cars

```text
id                 VARCHAR(40) PRIMARY KEY   网址短名，例如 vellfire（小写字母、数字、连字符）
owner_id           UUID NOT NULL → users.id（RESTRICT）
listed             BOOLEAN NOT NULL          车主选择上架
name, make, model, plate, type, fuel, transmission, drive, color, color_name   TEXT NOT NULL
year               INT NULL
seats, bags        INT NOT NULL
daily_rate, extra_km_rate, bond                NUMERIC NOT NULL
min_days, min_age, min_licence_years, free_cancel_days   INT NOT NULL
km_included_zh, km_included_en, fuel_rule, roadside, tyre_pressure   TEXT NOT NULL
pickups, returns   JSONB NOT NULL   [{zh, en, fee}]，fee 为异地还车费，0 表示不收
rules              JSONB NOT NULL   ["不可吸烟", …]
rules_en           JSONB NOT NULL   ["No smoking", …]，空数组表示没有英文
fuel_rule_en, color_name_en   TEXT NOT NULL   英文；空串表示没有
snow_chains        BOOLEAN NOT NULL
insurance          JSONB NULL       保单要点：insurer, policyRef, coverType, coversHire, cover, excess,
                                    extraExcess, extraExcessEn, drivers, exclusions[], expiry, pages{use, excess, drivers, exclusions}，
                                    以及英文 coverTypeEn, coverEn, driversEn, exclusionsEn[]
policy_path        TEXT NULL        保单原件（确认保单时写入；PDF 才给租户看）
rego_expiry, wof_expiry   DATE NULL
fitness_type   TEXT NULL     WOF 或 COF（AI 从标签读出「Warrant / Certificate of Fitness」）；没读到为 null，显示「WOF / COF」
ruc_until_km       INT NULL         柴油车 RUC 有效到的里程
odometer_km        INT NULL         最近一次确认的仪表盘里程
odometer_read_on   DATE NULL
next_service_date  DATE NULL        保养贴纸：下次保养日期
next_service_km    INT NULL         保养贴纸：下次保养里程
tour_version       INT NOT NULL     漫游每重建一次加 1（图片地址带版本号）
tour_nodes         JSONB NOT NULL   [{id, label, file, depth, position[x 右, y 下, z 前], lowLight}]，车头的机位在前；
                                    label 存区域代码和左右（如 front_seats:left），展示时按语言生成
tour_warnings      JSONB NOT NULL   提醒「代码:拍摄 id」：session_gap、single_shot、unplaced（展示时转成当前语言）
spin_version       INT NOT NULL     车外 360 的版本（0 = 没有；每次重新生成加 1，文件在 files/cars/{id}/spin/v{n}/full|small/NN.jpg）
spin_frames, spin_width, spin_height  INT  画面张数（一般 72）和大图尺寸
spin_drag_left_next BOOL           往左拖是下一张（由绕车方向决定）
spin_warnings      JSONB NOT NULL   提醒代码：no_loop、few_frames、blurry、unstable、shaky
spin_building      BOOL             正在处理（上传的帧在 files/cars/{id}/spin/source/）
spin_error         JSONB NULL       上次失败原因（中英两份）
tour_building      BOOLEAN NOT NULL 正在重新生成漫游
tour_error         JSONB NULL       上次生成失败的原因 {zh, en}
created_at         TIMESTAMPTZ NOT NULL
```

- 车牌、品牌、车型、到期日、里程、座位、胎压、保单只通过「拍资料 → 确认」写入（`DocumentKinds.Apply`）；价格和规则由车主直接改。
- 租户能否看到：`listed` 且 TSL、Rego、WOF、保单（承保出租）、RUC（如有）都没过期（`Compliance.Visible`）。不单独存「是否可见」。

## 3. car_documents（登记资料的每一次拍摄）

```text
id            UUID PRIMARY KEY
owner_id      UUID NOT NULL → users.id（CASCADE）
car_id        VARCHAR(40) NULL → cars.id（CASCADE）   车主本人的资料（TSL）为空
kind          TEXT NOT NULL    rego、wof、ruc、dashboard、door_placard、policy、tsl
file_path     TEXT NOT NULL    原件（照片转成 JPEG，PDF 原样）
status        TEXT NOT NULL    recognized（AI 已读，待确认）、manual（没有 AI，手动填写）、confirmed
fields        JSONB NOT NULL   {字段: 值}，值都是字符串；字段由 kind 决定
error         TEXT NULL        AI 读不出来的原因
created_at    TIMESTAMPTZ NOT NULL
confirmed_at  TIMESTAMPTZ NULL
```

- 索引：`(owner_id, car_id, kind)`。每种资料以最新一次为准，旧的保留（可追溯）。

## 4. car_photos（引导拍照的照片）

```text
id           UUID PRIMARY KEY
car_id       VARCHAR(40) NOT NULL → cars.id（CASCADE）
handover_id  UUID NULL → handovers.id（CASCADE）   车主登记的照片为空
stage        TEXT NOT NULL    listing（登记，详情页展示）、pickup（取车）、return（还车）
angle        TEXT NOT NULL    front、front_left、left、rear_left、rear、rear_right、right、front_right、dashboard
file_path    TEXT NOT NULL
verdict      TEXT NOT NULL    pass、retake（需要重拍）、unchecked（没有 AI）
reason       TEXT NULL        重拍原因，或 AI 没检查成的原因
readings     JSONB NOT NULL   仪表盘：{odometerKm, fuel, warnings}；其他角度为 {}
created_at   TIMESTAMPTZ NOT NULL
```

- 索引：`(car_id, handover_id, stage, angle)`。同一 stage、同一角度重拍时删除旧的一条和文件，每个角度只留一张。
- listing 不收 dashboard（登记时的里程在资料「仪表盘」里确认）。

## 5. handovers（交接）

```text
id           UUID PRIMARY KEY      也是给租户的链接里的 id
car_id       VARCHAR(40) NOT NULL → cars.id（CASCADE）
renter_name  TEXT NOT NULL
request_id   UUID NULL             从哪份租车申请开始的交接（车主在申请页点「开始交接」）
created_at   TIMESTAMPTZ NOT NULL
```

## 5a. renters（租户库，本网站车主共享）

```text
id              UUID PRIMARY KEY
full_name, licence_number, licence_country, phone, email, address  TEXT   （驾照是最近一次用的）
dob             DATE NULL   INDEX（按「姓名 + 生日」认人）
licence_expiry  DATE NULL
created_at, updated_at  TIMESTAMPTZ
```
车主接受租车申请时建立或更新。认人：同一本驾照 → 姓名 + 出生日期 → 电话 / 邮箱相同只提醒（见 RenterMatcher）。

## 5a'. renter_licences（租户用过的驾照）

```text
id           UUID PRIMARY KEY
renter_id    → renters.id（CASCADE）
licence_key  TEXT NOT NULL UNIQUE  规范化的「签发地|驾照号码」（大写，去掉空格横线；NZ / New Zealand 等同）
country, number  TEXT
expiry       DATE NULL
created_at   TIMESTAMPTZ
```

## 5b. rental_requests（租车申请）

```text
id              UUID PRIMARY KEY
car_id          → cars.id（CASCADE）
renter_id       UUID NULL → renters.id（SET NULL）  接受时关联
status          draft / new / accepted / declined / completed / no_show / cancelled（车主取消）/ withdrawn（租户取消）
secret          TEXT   租户提交时的凭据（租户不登录）
reference       TEXT UNIQUE  R-XXXXX
intent          JSONB  租户填的意向（RentalIntent）
licence_files   JSONB  驾照文件路径列表（照片或 PDF，files/requests/{id}/licence-n.jpg|pdf）
licence         JSONB  AI 读出的驾照内容（LicenceReading）
licence_error   JSONB  AI 没读成的原因（中英）
checks          JSONB  提交时的检查清单 [{code, level, text{zh,en}}]
days INT, total NUMERIC(10,2), owner_note TEXT
created_at, submitted_at, decided_at  TIMESTAMPTZ
contract_downloaded_at  TIMESTAMPTZ NULL   -- 合同第一次被下载 / 打印（租户或车主），之后进入「车辆与租户登记簿」（GET /api/owner/register），之后不再移出
register_note   TEXT NULL  车主在登记簿里给这一行的备注（最多 40 字）
INDEX (car_id, status)
```
只拍了驾照没提交的 draft 保留 2 天，下次有人拍驾照时连照片一起删。

## 5c. renter_records（用车记录）

```text
id          UUID PRIMARY KEY
renter_id   → renters.id（CASCADE）
request_id  UUID NULL     哪份申请（从申请页填的）
car_id      VARCHAR(40)   车主自己的车
owner_id    → users.id（RESTRICT）  谁记的
kind        rental / no_show / note
on_time BOOL, damage none/minor/major, fuel_ok BOOL, clean_ok BOOL, payment ok/late/unpaid, fines none/paid/unpaid, rating 1–5
note        TEXT
created_at  TIMESTAMPTZ
```

## 6. tour_captures（车内全景的每段拍摄）

```text
id           UUID PRIMARY KEY
car_id       VARCHAR(40) NOT NULL → cars.id（CASCADE）
zone         TEXT NULL          AI 认出的区域：front_seats、second_row、third_row、boot
file_name    TEXT NOT NULL      上传时的文件名
status       TEXT NOT NULL      queued、processing、done、failed
stage        TEXT NULL          processing 时的阶段代码：stitching、reviewing
verdict      TEXT NULL          done 时：pass 或 retake
problems     JSONB NOT NULL     [{code, message}]，代码见 TourRules.Messages
captured_at  TIMESTAMPTZ NULL   视频文件里的拍摄时间
chosen       JSONB NULL         {image, windscreenYaw, person[yaw 起, yaw 止, 俯仰下, 俯仰上], exposure}；image 为按重力转水平的候选帧
error        JSONB NULL         failed 时的原因 {zh, en}
created_at   TIMESTAMPTZ NOT NULL
```

- 索引：`car_id`。一辆车可以有任意多段；删除一段时连文件夹一起删。
