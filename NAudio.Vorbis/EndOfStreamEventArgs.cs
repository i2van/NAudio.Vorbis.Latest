using System;

namespace NAudio.Vorbis;

/// <summary>
/// The event arguments for the <see cref="VorbisSampleProvider.EndOfStream"/> event.
/// </summary>
[Serializable]
public class EndOfStreamEventArgs : EventArgs
{
    /// <summary>
    /// Creates a new instance of <see cref="EndOfStreamEventArgs"/>.
    /// </summary>
    public EndOfStreamEventArgs()
    {
    }

    /// <summary>
    /// Gets or sets whether to advance to the next stream. The default is <see langword="false"/>.
    /// </summary>
    public bool AdvanceToNextStream { get; set; }

    /// <summary>
    /// Gets or sets whether to keep the ended stream when advancing, or to dispose it and remove it from the list. The default is <see langword="true"/>.
    /// </summary>
    public bool KeepStream { get; set; } = true;
}