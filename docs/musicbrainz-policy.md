# MusicBrainz API policy

Official references: https://musicbrainz.org/doc/MusicBrainz_API and https://musicbrainz.org/doc/MusicBrainz_API/Rate_Limiting (checked 2026-12-13). Data licensing: https://musicbrainz.org/doc/MusicBrainz_Database/License. Public metadata lookups do not need an API key; noncommercial use is free. Commercial users should check MetaBrainz terms. Do not assume unlimited service availability.

Client policy:
- One shared request gate across all MusicBrainz calls in the process, concurrency one, minimum 1200 ms between starts. Coordinate multiple processes on the same IP or do not run them together. Never bypass blocks.
- Identify the app/version and maintainer contact URL in User-Agent, e.g. LastFmMusicBrainzNormalizer/0.1 (https://github.com/attilabertok/lastfm-musicbrainz-normalizer).
- 503/429: respect Retry-After when provided; exponential backoff with jitter (5s, 10s, 20s, 40s, 80s suggested); stop after bounded attempts and preserve progress. Handle transient network and server errors similarly. Treat invalid requests, forbidden responses and persistent failures as actionable errors; no aggressive retry.
- Cache successful lookups, avoid routine polling and synchronized periodic batch starts. No default live calls from automated tests. Support offline mode and manual refresh.
- Use API lookup before text search; search is paginated, never assume top hit is correct.
- Public data dump is an alternative for truly large workloads: https://musicbrainz.org/doc/MusicBrainz_Database/Download.

Examples (JSON format):
    GET /ws/2/release/{id}?inc=recordings+release-groups+artist-credits&fmt=json
    GET /ws/2/recording/{id}?inc=artist-credits+releases&fmt=json
    GET /ws/2/release-group/{id}?fmt=json

Validate response shapes against official examples before relying on optional fields. Release-group earliest date may need a separate lookup. Track lengths and recording lengths may differ; missing values are legitimate.

The milestone 2 fixtures follow the MusicBrainz JSON serializers for [releases](https://github.com/metabrainz/musicbrainz-server/blob/master/lib/MusicBrainz/Server/WebService/Serializer/JSON/2/Release.pm), [mediums and tracks](https://github.com/metabrainz/musicbrainz-server/blob/master/lib/MusicBrainz/Server/WebService/Serializer/JSON/2/Medium.pm), [recordings](https://github.com/metabrainz/musicbrainz-server/blob/master/lib/MusicBrainz/Server/WebService/Serializer/JSON/2/Recording.pm) and [release groups](https://github.com/metabrainz/musicbrainz-server/blob/master/lib/MusicBrainz/Server/WebService/Serializer/JSON/2/ReleaseGroup.pm).
