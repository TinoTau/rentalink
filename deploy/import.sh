#!/usr/bin/env bash
# 把本机导出的数据（export-local.cmd 生成的 rentalink-db.sql 和 rentalink-files.tgz）导入服务器。
# 会清空服务器上现有的数据。用法（在仓库根目录）：
#   bash deploy/import.sh /root/rentalink-db.sql /root/rentalink-files.tgz
set -euo pipefail
cd "$(dirname "$0")/.."
sql=${1:?rentalink-db.sql 的路径}
files=${2:?rentalink-files.tgz 的路径}
compose="docker compose -f deploy/docker-compose.yml"
read -r -p "这会清空服务器上现有的数据库和上传的文件，继续吗？(yes/no) " ok
[ "$ok" = "yes" ] || exit 1
$compose stop api
$compose exec -T db psql -U rentalink -d postgres -c "DROP DATABASE IF EXISTS rentalink WITH (FORCE);" -c "CREATE DATABASE rentalink OWNER rentalink;"
$compose exec -T db psql -U rentalink -d rentalink -v ON_ERROR_STOP=1 < "$sql"
docker run --rm -v rentalink_files:/data/files -v "$(cd "$(dirname "$files")" && pwd)":/in alpine \
  sh -c "rm -rf /data/files/* && tar xzf /in/$(basename "$files") -C /data && chown -R 1654:1654 /data/files"
$compose start api
echo "导入完成。用本机的车主账号登录；如果用的是演示账号，登录后请马上在「我的资料」改密码。"
