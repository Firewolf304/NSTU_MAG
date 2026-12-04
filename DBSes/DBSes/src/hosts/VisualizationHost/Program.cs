using Monitoring.Shared.Configuration;
using Monitoring.VisualizationHost.Configuration;
using Monitoring.VisualizationHost.Forms;
using Monitoring.VisualizationHost.Services;

ApplicationConfiguration.Initialize();

var configurationPath = Path.Combine(AppContext.BaseDirectory, VisualizationSettings.ConfigurationRelativePath);
var configuration = ConfigurationLoader.Load(configurationPath);
var databasePath = Path.Combine(AppContext.BaseDirectory, VisualizationSettings.DatabaseFileName);

Application.Run(new MainForm(configuration, new MonitoringEventRepository(databasePath)));
