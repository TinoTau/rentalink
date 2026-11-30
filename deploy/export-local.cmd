@echo off
chcp 65001 >nul
rem 把本机的数据（数据库 + 上传的照片、视频、保单、全景）导出成两个文件，上传到服务器后用 deploy/import.sh 导入。
rem 在仓库根目录双击或运行：deploy\export-local.cmd   输出：rentalink-db.sql、rentalink-files.tgz（在仓库根目录，已被 .gitignore 忽略）
cd /d "%~dp0.."
docker exec rentalink-postgres pg_dump -U rentalink --no-owner --no-acl rentalink > rentalink-db.sql || (echo [!] 导出数据库失败：本机的数据库容器开着吗？ & pause & exit /b 1)
tar -czf rentalink-files.tgz -C backend\Rentalink.Api\App_Data files || (echo [!] 打包文件失败 & pause & exit /b 1)
echo 已导出 rentalink-db.sql 和 rentalink-files.tgz
pause
