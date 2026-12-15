param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\assets\sounds')
)

New-Item -ItemType Directory -Force -Path $OutputPath | Out-Null

function Write-Chime(
    [string]$Name,
    [double[]]$Frequencies,
    [double[]]$Durations,
    [double]$AttackSeconds,
    [double]$Brightness)
{
    $sampleRate = 44100
    $gapSamples = [int](0.06 * $sampleRate)
    $samples = [System.Collections.Generic.List[int16]]::new()
    for ($note = 0; $note -lt $Frequencies.Count; $note++)
    {
        $duration = $Durations[$note]
        $count = [int]($duration * $sampleRate)
        $frequency = $Frequencies[$note]
        $attack = [Math]::Min($AttackSeconds, $duration / 3)
        $release = [Math]::Min(0.14, $duration / 3)
        $normalization = 1 + (1.35 * $Brightness)
        for ($index = 0; $index -lt $count; $index++)
        {
            $elapsed = $index / [double]$sampleRate
            $remaining = $duration - (($index + 1) / [double]$sampleRate)
            $attackEnvelope = [Math]::Sin(
                [Math]::PI / 2 * [Math]::Min(
                    [double]1,
                    $elapsed / $attack))
            $releaseEnvelope = [Math]::Sin(
                [Math]::PI / 2 * [Math]::Min(
                    [double]1,
                    $remaining / $release))
            $decay = [Math]::Exp(-2.6 * $elapsed / $duration)
            $phase = 2 * [Math]::PI * $frequency * $elapsed
            $voice = (
                [Math]::Sin($phase) +
                ($Brightness * [Math]::Sin((2.01 * $phase) + 0.35)) +
                (0.35 * $Brightness * [Math]::Sin((3.98 * $phase) + 1.1))) /
                $normalization
            $sample = 16800 * $attackEnvelope * $attackEnvelope *
                $releaseEnvelope * $releaseEnvelope * $decay * $voice
            $samples.Add([int16][Math]::Round($sample))
        }
        if ($note -lt $Frequencies.Count - 1)
        {
            for ($silence = 0; $silence -lt $gapSamples; $silence++)
            {
                $samples.Add(0)
            }
        }
    }

    $path = Join-Path $OutputPath $Name
    $stream = [System.IO.File]::Create($path)
    $writer = [System.IO.BinaryWriter]::new($stream)
    $dataBytes = $samples.Count * 2
    $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
    $writer.Write([int32](36 + $dataBytes))
    $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVE'))
    $writer.Write([Text.Encoding]::ASCII.GetBytes('fmt '))
    $writer.Write([int32]16)
    $writer.Write([int16]1)
    $writer.Write([int16]1)
    $writer.Write([int32]$sampleRate)
    $writer.Write([int32]($sampleRate * 2))
    $writer.Write([int16]2)
    $writer.Write([int16]16)
    $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
    $writer.Write([int32]$dataBytes)
    foreach ($sample in $samples)
    {
        $writer.Write($sample)
    }
    $writer.Dispose()
    $stream.Dispose()
}

Write-Chime 'BrightChime.wav' @(880, 1320) @(0.3, 0.5) 0.01 0.28
Write-Chime 'TwoNoteChime.wav' @(660, 990) @(0.42, 0.56) 0.018 0.2
Write-Chime 'SoftPulse.wav' @(392, 523.25) @(0.5, 0.64) 0.04 0.08
