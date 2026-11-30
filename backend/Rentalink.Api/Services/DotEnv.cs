namespace Rentalink.Api.Services;

/// <summary>
/// 启动时读仓库根目录的 .env（KEY=VALUE，# 开头是注释），设成环境变量，这样不管怎么启动 API
/// （start-dev.cmd、dotnet run、Visual Studio、Rider）都能拿到 AI 密钥等配置。
/// 已经设了的环境变量不覆盖（服务器上用真正的环境变量）；值为空的行跳过。
/// 从当前目录往上找，最多 4 层（backend/Rentalink.Api → 仓库根目录）。返回读到的 .env 路径，没有为 null。
/// </summary>
public static class DotEnv
{
    public static string? Load(string? start = null)
    {
        var dir = new DirectoryInfo(start ?? Directory.GetCurrentDirectory());
        for (var i = 0; i < 5 && dir is not null; i++, dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, ".env");
            if (!File.Exists(file))
            {
                continue;
            }

            foreach (var raw in File.ReadAllLines(file))
            {
                var line = raw.Trim().TrimStart('﻿');
                var eq = line.IndexOf('=');
                if (line.Length == 0 || line.StartsWith('#') || eq <= 0)
                {
                    continue;
                }

                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim().Trim('"');
                if (value.Length > 0 && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                {
                    Environment.SetEnvironmentVariable(key, value);
                }
            }

            return file;
        }

        return null;
    }
}
