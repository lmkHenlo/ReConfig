namespace ReConfig.Platform.Blocking
{
    /// <summary>
    /// One way of keeping the game from reacting to keyboard and mouse while the overlay is open. A layer only
    /// touches what it engaged, and puts back what it changed.
    /// </summary>
    internal interface IBlockLayer
    {
        /// <summary>Short description for the Settings tab and the log, e.g. "Input System keyboard and mouse".</summary>
        string Name { get; }

        /// <summary>Starts blocking. False if the layer can't do anything in this game (yet); it is asked again next time.</summary>
        bool Engage();

        /// <summary>Every frame while blocking: undo whatever the game changed back.</summary>
        void Maintain();

        /// <summary>Stops blocking and restores what <see cref="Engage"/> changed.</summary>
        void Release();
    }
}
