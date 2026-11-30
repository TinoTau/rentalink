#!/usr/bin/env bash
# 每天备份数据库和上传的文件到 /root/rentalink-backups，保留 14 天。
# 安装：crontab -e，加一行   30 3 * * * /root/rentalink/deploy/backup.sh >> /root/rentalink-backups/backup.log 2>&1
set -euo pipefail
cd "$(dirname "$0")/.."
out=/root/rentalink-backups
mkdir -p "$out"
stamp=$(date +%Y%m%d-%H%M)
docker compose -f deploy/docker-compose.yml exec -T db pg_dump -U rentalink --no-owner --no-acl rentalink | gzip > "$out/db-$stamp.sql.gz"
docker run --rm -v rentalink_files:/data/files:ro -v "$out":/backup alpine tar czf "/backup/files-$stamp.tgz" -C /data files
find "$out" -name 'db-*.sql.gz' -mtime +14 -delete
find "$out" -name 'files-*.tgz' -mtime +14 -delete
echo "$(date) backup ok: db-$stamp.sql.gz files-$stamp.tgz"
