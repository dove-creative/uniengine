using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlackThunder.UniEngine.Utilities.Json;

namespace BlackThunder.GeoSystem.Storage
{
    public static class JsonSerializerOptionsExtensions
    {
        /// <summary>
        /// Adds the converters of the values that GeoSystem has, with those of UniEngine that they need. A converter
        /// that is there already stays.
        /// </summary>
        public static JsonSerializerOptions AddGeoSystemConverters(this JsonSerializerOptions options)
        {
            options.AddUniEngineConverters();
            var converters = new JsonConverter[]
            {
                new LocationJsonConverter(),
                new HingeJsonConverter<Vector2, float>(),
                new HingeJsonConverter<Vector3, Quaternion>(),
            };

            foreach (var converter in converters)
                if (!options.Converters.Any(each => each.GetType() == converter.GetType()))
                    options.Converters.Add(converter);
            return options;
        }
    }
}
