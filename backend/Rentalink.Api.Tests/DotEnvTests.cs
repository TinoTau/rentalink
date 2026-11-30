using Rentalink.Api.Services;

namespace Rentalink.Api.Tests;

public class DotEnvTests
{
    [Fact]
    public void Reads_the_env_file_from_a_parent_folder_without_overriding_existing_variables()
    {
        var root = Directory.CreateTempSubdirectory("dotenv");
        var inner = Directory.CreateDirectory(Path.Combine(root.FullName, "backend", "Rentalink.Api"));
        var suffix = Guid.NewGuid().ToString("N")[..8];
        File.WriteAllText(Path.Combine(root.FullName, ".env"),
            $"﻿# 注释\nRL_TEST_A_{suffix}=secret-value\nRL_TEST_B_{suffix}=\"from-file\"\nRL_TEST_EMPTY_{suffix}=\n");
        Environment.SetEnvironmentVariable($"RL_TEST_B_{suffix}", "already-set");

        Assert.Equal(Path.Combine(root.FullName, ".env"), DotEnv.Load(inner.FullName));
        Assert.Equal("secret-value", Environment.GetEnvironmentVariable($"RL_TEST_A_{suffix}"));
        Assert.Equal("already-set", Environment.GetEnvironmentVariable($"RL_TEST_B_{suffix}"));
        Assert.Null(Environment.GetEnvironmentVariable($"RL_TEST_EMPTY_{suffix}"));
        root.Delete(true);
    }
}
