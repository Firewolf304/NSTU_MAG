rule Hardcoded_Secrets_In_Json_Configuration
{
    meta:
        description = "Detects hard-coded credential values in JSON application configuration files"
        author = "JobProvider security laboratory"
        date = "2026-11-25"
        cwe = "CWE-798"
        owasp = "A02:2021 - Cryptographic Failures"

    strings:
        $provider_secret = /"(Token|ClientId|ClientSecret)"[\x20\x09]*:[\x20\x09]*"[A-Za-z0-9_\-]{20,}"/
        $connection_password = /"(Postgres|Redis|ClickHouse)"[\x20\x09]*:[\x20\x09]*"[^"]*(Password=|password=)[^,;"]{6,}/
        $rabbit_password = /"Password"[\x20\x09]*:[\x20\x09]*"[^"\x20\x09]{6,}"/

    condition:
        any of them
}