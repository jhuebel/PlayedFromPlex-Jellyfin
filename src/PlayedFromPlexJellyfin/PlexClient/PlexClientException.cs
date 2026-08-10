using System;

namespace PlayedFromPlexJellyfin.PlexClient
{
    public enum PlexErrorKind
    {
        Unreachable,
        Unauthorized,
        NotFound,
        UnexpectedResponse
    }

    public class PlexClientException : Exception
    {
        public PlexErrorKind ErrorKind { get; }

        public PlexClientException(PlexErrorKind errorKind, string message)
            : base(message)
        {
            ErrorKind = errorKind;
        }

        public PlexClientException(PlexErrorKind errorKind, string message, Exception innerException)
            : base(message, innerException)
        {
            ErrorKind = errorKind;
        }
    }
}
