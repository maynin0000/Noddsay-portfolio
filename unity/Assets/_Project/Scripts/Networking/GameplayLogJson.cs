using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Noddsay.Networking
{
    internal static class GameplayLogJson
    {
        // Local UTC offset changes must not change a replay's immutable body hash.
        internal static JObject Parse(string json)
        {
            using(var reader=new JsonTextReader(new StringReader(json)) { DateParseHandling=DateParseHandling.None })
                return JObject.Load(reader);
        }
    }
}
