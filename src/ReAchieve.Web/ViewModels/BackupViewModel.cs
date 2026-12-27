using ReAchieve.Core.Stores;

namespace ReAchieve.Web.ViewModels;

/// <summary>The "Back up database" action (SPEC 5.7 page 8).</summary>
public sealed class BackupViewModel(IDatabaseBackup backup)
{
    public string Folder { get; set; } = backup.DefaultFolder;

    public bool IsRunning { get; private set; }

    public BackupResult? Result { get; private set; }

    public async Task BackUpAsync(CancellationToken cancellationToken = default)
    {
        if (IsRunning)
        {
            return;
        }

        IsRunning = true;
        Result = null;
        try
        {
            Result = await backup.BackUpAsync(Folder, cancellationToken);
        }
        finally
        {
            IsRunning = false;
        }
    }
}
