param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\assets\sounds')
)

New-Item -ItemType Directory -Force -Path $OutputPath | Out-Null

function Write-Chime(
    [string]$Name,
    [double[]]$Frequencies,
    [double[]]$Durations)
{
    $sampleRate = 22050
    $samples = [System.Collections.Generic.List[int16]]::new()
    for ($note = 0; $note -lt $Frequencies.Count; $note++)
    {
        $count = [int]($Durations[$note] * $sampleRate)
        $frequency = $Frequencies[$note]
        for ($index = 0; $index -lt $count; $index++)
        {
            $progress = $index / [double]$count
            $envelope = [Math]::Sin([Math]::PI * $progress)
            $fundamental = [Math]::Sin(2 * [Math]::PI * $frequency * $index / $sampleRate)
            $harmonic = 0.2 * [Math]::Sin(
                2 * [Math]::PI * $frequency * 2 * $index / $sampleRate)
            $samples.Add([int16](18000 * $envelope * ($fundamental + $harmonic)))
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

Write-Chime 'BrightChime.wav' @(880, 1320) @(0.22, 0.42)
Write-Chime 'TwoNoteChime.wav' @(660, 990) @(0.32, 0.46)
Write-Chime 'SoftPulse.wav' @(392, 523.25) @(0.38, 0.58)
