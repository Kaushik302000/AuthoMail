using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using System.Web;

namespace AM.Web
{
    public class CustomMultipartFormDataStreamProvider : MultipartFormDataStreamProvider
    {
        public CustomMultipartFormDataStreamProvider(string rootPath) : base(rootPath)
        {
        }

        public CustomMultipartFormDataStreamProvider(string rootPath, int bufferSize) : base(rootPath, bufferSize)
        {
        }
        /// <summary>
        /// If we receives double quotes ("") in the headers, then this override method will replace it with empty string as "" is considered as an invalid character, and unable to read the stream and will throw exception if not replaced. 
        /// </summary>
        /// <param name="parent"></param>
        /// <param name="headers"></param>
        /// <returns></returns>
        public override Stream GetStream(HttpContent parent, HttpContentHeaders headers)
        {
            if (headers.ContentDisposition == null)
            {
                if (headers.GetValues("Content-Disposition").First().Contains("name"))
                {
                    var oldHeaderValue = headers.First().Value.First().Split(';');
                    var keyName = oldHeaderValue[1].Split('=')[1].Replace("\"", "");
                    var fileName = oldHeaderValue[2].Split('=')[1].Replace("\"", "");
                    var newHeaderValue = string.Format("{0}; name=\"{1}\"; filename=\"{2}\"", oldHeaderValue[0], keyName, fileName);

                    headers.Remove("Content-Disposition");
                    headers.Add("Content-Disposition", newHeaderValue);
                }
            }
            return base.GetStream(parent, headers);
        }

    }
}