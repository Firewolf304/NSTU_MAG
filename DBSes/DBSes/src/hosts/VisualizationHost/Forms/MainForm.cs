using Monitoring.Shared.Configuration;
using Monitoring.Shared.Models;
using Monitoring.VisualizationHost.Services;

namespace Monitoring.VisualizationHost.Forms;

public sealed class MainForm : Form
{
    private readonly Dictionary<int, Panel> _objectIndicators = [];
    private readonly Label _statusLabel = new() { AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly StateReceiver _receiver;
    private readonly MonitoringEventRepository _repository;
    private readonly CancellationTokenSource _cancellation = new();

    public MainForm(MonitoringConfiguration configuration, MonitoringEventRepository repository)
    {
        _repository = repository;
        _receiver = new StateReceiver(configuration.Network.Port);
        _receiver.MessageReceived += HandleMessageAsync;
        _receiver.ReceptionError += message => BeginInvoke(() => _statusLabel.Text = $"Ошибка: {message}");

        Text = "Мониторинг удалённых объектов";
        MinimumSize = new Size(600, 400);
        StartPosition = FormStartPosition.CenterScreen;

        var header = new Label
        {
            Dock = DockStyle.Top,
            Height = 42,
            Padding = new Padding(12),
            Text = $"Ожидание данных на 127.0.0.1:{configuration.Network.Port}"
        };
        var objectsPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(12) };
        for (var objectId = 1; objectId <= configuration.Simulation.ObjectCount; objectId++)
            objectsPanel.Controls.Add(CreateObjectCard(objectId));

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(12, 0, 12, 0) };
        statusPanel.Controls.Add(_statusLabel);
        Controls.Add(objectsPanel);
        Controls.Add(statusPanel);
        Controls.Add(header);

        Shown += async (_, _) => await StartReceiverAsync();
        FormClosing += async (_, _) => await StopReceiverAsync();
    }

    private Control CreateObjectCard(int objectId)
    {
        var card = new Panel { Width = 150, Height = 95, Margin = new Padding(8), BorderStyle = BorderStyle.FixedSingle };
        var caption = new Label { Dock = DockStyle.Top, Height = 28, Text = $"Объект {objectId}", TextAlign = ContentAlignment.MiddleCenter };
        var indicator = new Panel { Dock = DockStyle.Fill, BackColor = Color.Gray, Margin = new Padding(16, 5, 16, 12) };
        card.Controls.Add(indicator);
        card.Controls.Add(caption);
        _objectIndicators.Add(objectId, indicator);
        return card;
    }

    private async Task StartReceiverAsync()
    {
        try
        {
            await _repository.InitializeAsync(_cancellation.Token);
            _ = _receiver.RunAsync(_cancellation.Token);
            _statusLabel.Text = "Сервер запущен. Ожидание сообщений...";
        }
        catch (Exception exception)
        {
            _statusLabel.Text = $"Не удалось запустить сервер: {exception.Message}";
        }
    }

    private async Task HandleMessageAsync(StateChangeMessage message)
    {
        await _repository.SaveAsync(message, _cancellation.Token);
        if (IsDisposed || !_objectIndicators.TryGetValue(message.ObjectId, out var indicator)) return;

        BeginInvoke(() =>
        {
            indicator.BackColor = message.State == ObjectState.Working ? Color.ForestGreen : Color.Firebrick;
            _statusLabel.Text = $"{message.OccurredAtUtc.LocalDateTime:G}: объект {message.ObjectId} — {GetStateCaption(message.State)}";
        });
    }

    private async Task StopReceiverAsync()
    {
        _cancellation.Cancel();
        await _receiver.DisposeAsync();
        _cancellation.Dispose();
    }

    private static string GetStateCaption(ObjectState state) => state == ObjectState.Working ? "исправен" : "неисправен";
}
