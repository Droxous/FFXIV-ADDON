using NotificationMasterAPI;

namespace Questionable.External;

[RegisterSingleton]
internal sealed class NotificationMasterIpc(IDalamudPluginInterface pluginInterface, Configuration configuration, PhoneAlert phoneAlert) : Ipc
{
    public override string InternalName => "NotificationMaster";
    public override bool IsReady() => IpcInvoke.SafeFunc(() => IsLoaded() && Enabled, fallback: false);
    private readonly NotificationMasterApi _api = new(pluginInterface);

    public bool Enabled => _api.IsIPCReady();

    public static string SoundFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");

    // The end of a run is always worth an alert, even right after another one.
    public void NotifyEnd(string message)
    {
        if (configuration.Notifications.NotifyOnCriticalFailure)
            Notify(message, always: true);
    }

    public void Notify(string message) => Notify(message, always: false);

    private void Notify(string message, bool always)
    {
        var config = configuration.Notifications;
        if (config.Enabled)
            _ = phoneAlert.Send(message, always);
        if (!config.Enabled || !Enabled || config.OnlyWhenUnfocused && _api.IsGameWindowActivated())
            return;

        PlaySound(config.Sound);

        if (config.ShowTrayMessage)
            _api.DisplayTrayNotification(Brand.Name, message);

        if (config.FlashTaskbar)
            _api.FlashTaskbarIcon();
    }

    public void NotifyOnFailure(string message)
    {
        if (configuration.Notifications.NotifyOnCriticalFailure)
            Notify(message);
    }

    public void PlaySound(string sound)
    {
        if (!string.IsNullOrEmpty(sound))
            _api.PlaySound(Path.Combine(SoundFolder, sound));
    }
}
