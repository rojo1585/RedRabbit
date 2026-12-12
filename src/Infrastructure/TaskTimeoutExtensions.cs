namespace RedRabbit.Infrastructure;

/// <summary>
/// Bounded waits on tasks that must never extend a shutdown sequence.
/// </summary>
internal static class TaskTimeoutExtensions
{
    /// <summary>
    /// Waits for <paramref name="task"/> to finish, for at most <paramref name="timeout"/>.
    /// Unlike <c>Task.WhenAny(task, Task.Delay(timeout))</c>, the timer is released as soon as
    /// the task finishes.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if the task finished in time, whatever its outcome
    /// (its exception is observed and not rethrown); <see langword="false"/> on timeout.
    /// </returns>
    public static async Task<bool> CompletesWithinAsync(this Task task, TimeSpan timeout)
    {
        try
        {
            await task.WaitAsync(timeout).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException) when (!task.IsCompleted)
        {
            return false;
        }
        catch (Exception)
        {
            // The task finished (faulted or cancelled): the caller only asked whether it finished.
            return true;
        }
    }
}
