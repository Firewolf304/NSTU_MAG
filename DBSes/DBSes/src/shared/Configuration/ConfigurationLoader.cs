using System.Text.Json;

namespace Monitoring.Shared.Configuration;

public static class ConfigurationLoader
{
    public static MonitoringConfiguration Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Общий файл конфигурации не найден.", path);

        var configuration = JsonSerializer.Deserialize<MonitoringConfiguration>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return configuration ?? throw new InvalidOperationException("Не удалось прочитать общий файл конфигурации.");
    }
}
