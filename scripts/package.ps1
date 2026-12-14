function Test-Package([string]$Path, [string]$Name, [string]$Version) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($Path))
    try {
        if ([Text.Encoding]::ASCII.GetString($reader.ReadBytes(4)) -ne 'TMOD') { throw 'Invalid package header' }
        $null = $reader.ReadString()
        $expected = [BitConverter]::ToString($reader.ReadBytes(20))
        $null = $reader.ReadBytes(256)
        $length = $reader.ReadInt32()
        $start = $reader.BaseStream.Position
        if ($length -ne $reader.BaseStream.Length - $start) { throw 'Invalid package length' }
        # tML embeds SHA-1 for corruption detection. Release sidecars use SHA-256.
        $digest = [Security.Cryptography.SHA1]::Create()
        try { $actual = [BitConverter]::ToString($digest.ComputeHash($reader.BaseStream)) }
        finally { $digest.Dispose() }
        if ($expected -ne $actual) { throw 'Invalid embedded package checksum' }
        $reader.BaseStream.Position = $start
        if ($reader.ReadString() -cne $Name -or $reader.ReadString() -ne $Version) { throw 'Unexpected mod identity or version' }
        $count = $reader.ReadInt32()
        $entries = for ($i=0; $i -lt $count; $i++) {
            $reader.ReadString()
            $null = $reader.ReadInt32()
            $null = $reader.ReadInt32()
        }
        foreach ($entry in @("$Name.dll",'Info','Localization/en-US.hjson')) {
            if ($entry -notin $entries) { throw "Missing package entry $entry" }
        }
    } finally { $reader.Dispose() }
}
