using System;

namespace BlackThunder.UniEngine.DirectMapping
{
    /// <summary>
    /// The path of one model and the texture on it. Two of them are equal when both are the same, so a place can tell
    /// whether it has to show something else.
    /// </summary>
    public record SourceModel
    {
        // Front
        /// <summary>
        /// What tells the model apart from others. It is passed on as it is, and the application reads it.
        /// </summary>
        public string ModelPath { get; }
        /// <summary>
        /// Null when nothing has decided about the texture.
        /// </summary>
        public SourceTexture Texture { get; }


        // Content
        public SourceModel(string modelPath, SourceTexture texture = null)
        {
            if (string.IsNullOrWhiteSpace(modelPath))
                throw new ArgumentException("A model needs a path.", nameof(modelPath));

            (ModelPath, Texture) = (modelPath, texture);
        }

        // The texture stays when there is no other one.
        internal SourceModel Cover(SourceTexture texture) =>
            texture == null || texture == Texture ? this : new SourceModel(ModelPath, texture);
    }
}
