# 部署到 Vultr

服务器上用 Docker 跑三样东西：

| 容器 | 内容 | 对外 |
|------|------|------|
| `web` | 网页（React 构建后的静态文件）+ Caddy：自动申请、续期 HTTPS 证书，`/api` 转给 API | 80、443 |
| `api` | ASP.NET Core API + 车内全景处理（Python、ffmpeg、深度模型） | 不对外，只在 Docker 内网 |
| `db` | PostgreSQL 16 | 不对外 |

数据都在 Docker 数据卷里：`pgdata`（数据库）、`files`（照片、视频、保单、驾照、全景）、`keys`（登录密钥）、`models`（深度模型，第一次处理车内全景时自动下载约 390 MB）、`caddy_data`（HTTPS 证书）。

部署用到的文件都在 `deploy/`：`docker-compose.yml`、`Dockerfile.api`、`Dockerfile.web`、`Caddyfile`、`.env.example`、`backup.sh`、`export-local.cmd`、`import.sh`。

## 0. 准备

1. **代码推到 GitHub。** 服务器从 GitHub 拉代码。`deploy/.env`、`*.key`、`App_Data/`、`test-assets/private/` 都在 .gitignore 里，不会被提交。
2. **域名。** 买一个域名（例如 `.co.nz`），稍后把 A 记录指到服务器 IP。没有域名也能先用 IP 试（只有 http，不要正式使用：车主登录和驾照照片必须走 https）。
3. **Anthropic 密钥。** 可以用本机同一个，建议在 Anthropic 控制台给服务器单独建一个，并设置每月消费上限。
4. **SSH 密钥（Windows）。** PowerShell 里运行 `ssh-keygen -t ed25519`，一路回车。公钥在 `C:\Users\<你>\.ssh\id_ed25519.pub`。

## 1. 在 Vultr 新建服务器

在 my.vultr.com 点 **Deploy +** → **Deploy New Server**：

| 选项 | 选什么 |
|------|--------|
| 类型 | Cloud Compute（Shared CPU）。想要更稳定的性能可以选 High Performance |
| 位置 | **Sydney**（离新西兰最近，延迟约 25–35 ms；Melbourne 也行） |
| 系统 | **Ubuntu 24.04 LTS x64** |
| 配置 | **2 vCPU / 4 GB 内存 / 80 GB 硬盘**（约 US$24/月）。车内全景处理要用 3 GB 左右内存，1–2 GB 的配置不够 |
| 附加 | 勾上 **Auto Backups**（自动备份，另收费，以页面显示为准）；IPv6 可以勾 |
| SSH Keys | **Add New**，粘贴 `id_ed25519.pub` 的内容 |
| 主机名 | `rentalink` |

点 **Deploy Now**，大约 1–2 分钟后得到服务器的 IPv4 地址。

**防火墙**（Vultr 左边菜单 Network → Firewall → Add Firewall Group）：允许入站 TCP 22（SSH，最好只允许你家的 IP）、TCP 80、TCP 443、UDP 443，其他都拒绝；然后在服务器设置里把这个防火墙组挂上。

**域名解析**：在买域名的地方加一条 A 记录，主机名 `@`（或 `www`），值是服务器 IPv4。生效通常几分钟到一小时，可以用 `nslookup 你的域名` 检查。

## 2. 装好服务器（只做一次）

PowerShell 里登录：`ssh root@服务器IP`，然后逐段运行：

```bash
# 更新系统、开 2 GB 交换空间（构建和处理全景时内存更宽裕）
apt-get update && apt-get -y upgrade
fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab

# 装 Docker
curl -fsSL https://get.docker.com | sh

# 拉代码
git clone https://github.com/TinoTau/rentalink.git /root/rentalink
cd /root/rentalink

# 配置（填域名、数据库密码、AI 密钥、车主注册邀请码）
cp deploy/.env.example deploy/.env
openssl rand -hex 24      # 生成一个数据库密码，复制到下面的 POSTGRES_PASSWORD
nano deploy/.env          # 填好后 Ctrl+O 保存，Ctrl+X 退出
chmod 600 deploy/.env
```

`deploy/.env` 要填：

- `DOMAIN`：网站域名，例如 `rentalink.co.nz`。
- `POSTGRES_PASSWORD`：上面生成的那串。
- `ANTHROPIC_API_KEY`：AI 密钥。
- `INVITE_CODE`：车主注册邀请码（必填，网站是公开的）。

## 3. 启动

```bash
cd /root/rentalink
docker compose -f deploy/docker-compose.yml up -d --build
```

第一次要构建镜像，大约 10–15 分钟。完成后检查：

```bash
docker compose -f deploy/docker-compose.yml ps                       # 三个都是 running / healthy
docker compose -f deploy/docker-compose.yml logs api | grep "AI recognition"   # 应该是 ON
docker compose -f deploy/docker-compose.yml logs web | grep -i certificate     # HTTPS 证书申请成功
```

浏览器打开 `https://你的域名`。

## 4. 数据：重新录入，或者把本机的搬上去

**A. 重新开始（推荐用于正式上线）**：打开 `https://你的域名/owner/login` → 注册（填邀请码）→ 补「我的资料」、拍 TSL 证书 → 新增车辆，按引导拍资料、外观照片、车内全景。

**B. 把本机现在的数据搬上去**（车辆、照片、全景、申请和租户库都会带过去，服务器上原有的数据会被清空）：

1. 本机（Windows），Docker 里的数据库开着时，在仓库根目录运行 `deploy\export-local.cmd`，得到 `rentalink-db.sql` 和 `rentalink-files.tgz`。
2. 传到服务器：
   ```powershell
   scp rentalink-db.sql rentalink-files.tgz root@服务器IP:/root/
   ```
3. 服务器上：
   ```bash
   cd /root/rentalink && bash deploy/import.sh /root/rentalink-db.sql /root/rentalink-files.tgz
   rm /root/rentalink-db.sql /root/rentalink-files.tgz
   ```
4. 用本机的账号登录。演示账号 `tino` 的密码是公开的 `Passw0rd!`，**登录后马上在「我的资料」→「修改密码」里改掉**。

本机测试时传过真实驾照的话，这些申请也会一起搬上去；不想要的话，先在本机运行 `seed-demo.cmd` 重置成干净的演示数据，再导出。

## 5. 备份

```bash
mkdir -p /root/rentalink-backups
crontab -e
# 加一行：每天 3:30（服务器时间，UTC）备份数据库和文件，保留 14 天
30 3 * * * /root/rentalink/deploy/backup.sh >> /root/rentalink-backups/backup.log 2>&1
```

备份存在服务器本机，服务器坏了会一起丢。偶尔把最新的备份下载到自己电脑：
`scp root@服务器IP:/root/rentalink-backups/db-*.sql.gz .`。Vultr 的 Auto Backups 是整机快照，可以作为第二份备份。

## 6. 更新版本

本机改好、推到 GitHub 后，在服务器上运行：

```bash
cd /root/rentalink && git pull && docker compose -f deploy/docker-compose.yml up -d --build
```

API 启动时会自动升级数据库结构。登录密钥存在数据卷里，更新后车主不用重新登录。

## 7. 常用命令

```bash
cd /root/rentalink
docker compose -f deploy/docker-compose.yml logs -f api      # 看 API 日志
docker compose -f deploy/docker-compose.yml restart api      # 重启 API（改了 deploy/.env 之后要 up -d 才生效）
docker system df                                             # 看磁盘占用
docker image prune -f                                        # 清掉旧镜像
```

## 8. 上线前再确认

- `INVITE_CODE` 已设置（API 日志里没有 "anyone can register" 的警告）。
- 演示账号的密码已经改掉，或者没有导入演示数据。
- 隐私政策页还没做（PRD 第 9 节）：网站收集驾照照片和租车记录，按 Privacy Act 2020 要告诉租户收集什么、给谁看、保存多久，正式对外开放前建议补上。
