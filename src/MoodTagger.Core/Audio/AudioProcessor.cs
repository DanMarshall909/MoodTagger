using MathNet.Numerics;
using MathNet.Numerics.IntegralTransforms;
using MoodTagger.Core.Models;
using MoodTagger.Core.Utils;
using NAudio.Wave;
using Complex = System.Numerics.Complex;

namespace MoodTagger.Core.Audio;

/// <summary>
///     Processes audio files to extract features for mood analysis
/// </summary>
public class AudioProcessor
{
    private readonly AppConfig _config;

    /// <summary>
    ///     Initializes a new instance of the AudioProcessor class
    /// </summary>
    /// <param name="config">Application configuration</param>
    public AudioProcessor(AppConfig config) => _config = config ?? throw new ArgumentNullException(nameof(config));

    /// <summary>
    ///     Extracts audio features from an MP3 file
    /// </summary>
    /// <param name="filePath">Path to the MP3 file</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Extracted audio features</returns>
    public async Task<AudioFeatures> ExtractFeaturesAsync(string filePath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath)) throw new FileNotFoundException($"File not found: {filePath}");

        // Create a temporary object to hold feature values
        float bpm = 0;
        var metadata = new Dictionary<string, string>();

        // Extract metadata using TagLib#
        await Task.Run(() => ExtractMetadata(filePath, metadata, ref bpm), cancellationToken);

        // Process audio using NAudio
        var audioFeatures = await Task.Run(() => ProcessAudio(filePath, metadata, bpm), cancellationToken);

        return audioFeatures;
    }

    /// <summary>
    ///     Extracts metadata from an MP3 file
    /// </summary>
    /// <param name="filePath">Path to the MP3 file</param>
    /// <param name="metadata">Dictionary to store metadata</param>
    /// <param name="bpm">BPM value to populate</param>
    private void ExtractMetadata(string filePath, Dictionary<string, string> metadata, ref float bpm)
    {
        try
        {
            using var file = TagLib.File.Create(filePath);
            var tags = file.Tag;

            if (!string.IsNullOrEmpty(tags.Title))
                metadata["Title"] = tags.Title;

            if (!string.IsNullOrEmpty(tags.FirstPerformer))
                metadata["Artist"] = tags.FirstPerformer;

            if (!string.IsNullOrEmpty(tags.Album))
                metadata["Album"] = tags.Album;

            if (tags.Year > 0)
                metadata["Year"] = tags.Year.ToString();

            if (tags.Genres.Length > 0)
                metadata["Genre"] = string.Join(", ", tags.Genres);

            if (tags.BeatsPerMinute > 0)
                bpm = tags.BeatsPerMinute;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error extracting metadata: {ex.Message}");
            // Continue processing even if metadata extraction fails
        }
    }

    /// <summary>
    ///     Processes audio to extract features
    /// </summary>
    /// <param name="filePath">Path to the MP3 file</param>
    /// <param name="metadata">Metadata dictionary</param>
    /// <param name="initialBpm">Initial BPM from metadata</param>
    /// <returns>Audio features</returns>
    private AudioFeatures ProcessAudio(string filePath, Dictionary<string, string> metadata, float initialBpm)
    {
        // Variables to hold feature values
        float bpm = initialBpm;
        float rmsEnergy = 0;
        float zeroCrossingRate = 0;
        float spectralCentroid = 0;
        float spectralFlux = 0;
        float spectralRolloff = 0;
        float spectralFlatness = 0;
        float bassPresence = 0;
        float midPresence = 0;
        float highPresence = 0;
        float rhythmStrength = 0;
        float rhythmRegularity = 0;
        float onsetDensity = 0;
        float[] waveformData = Array.Empty<float>();
        float[] spectralData = Array.Empty<float>();
        float[] mfccCoefficients = Array.Empty<float>();
        float[] beatHistogram = Array.Empty<float>();
        float[] energyEnvelope = Array.Empty<float>();

        try
        {
            using var reader = new AudioFileReader(filePath);
            // Resample if needed
            var resampler = new MediaFoundationResampler(reader, _config.SampleRate);

            // Read audio data
            var buffer = new float[reader.Length / sizeof(float)];
            var byteBuffer = new byte[buffer.Length * sizeof(float)];
            int bytesRead = resampler.Read(byteBuffer, 0, byteBuffer.Length);
            int samplesRead = bytesRead / sizeof(float);

            // Convert byte buffer to float buffer
            Buffer.BlockCopy(byteBuffer, 0, buffer, 0, bytesRead);

            // Resize buffer if needed
            if (samplesRead < buffer.Length) Array.Resize(ref buffer, samplesRead);

            // Store waveform data (downsampled for efficiency)
            waveformData = DownsampleArray(buffer, 10000);

            // Calculate basic features
            CalculateBasicFeatures(buffer, reader.WaveFormat.SampleRate, ref rmsEnergy,
                ref zeroCrossingRate, ref energyEnvelope, ref bassPresence,
                ref midPresence, ref highPresence);

            // Calculate spectral features using FFT
            CalculateSpectralFeaturesFFT(buffer, reader.WaveFormat.SampleRate,
                ref spectralCentroid, ref spectralFlux, ref spectralRolloff,
                ref spectralFlatness, ref spectralData, ref mfccCoefficients);

            // Calculate rhythm features
            CalculateRhythmFeatures(buffer, ref rhythmStrength, ref rhythmRegularity,
                ref onsetDensity, ref beatHistogram);

            // Detect BPM if not already set from metadata
            if (bpm <= 0)
            {
                bpm = DetectBpm(buffer, reader.WaveFormat.SampleRate);

                // Ensure we have a valid BPM
                if (bpm <= 0)
                {
                    // Use a default BPM based on the genre if available
                    if (metadata.TryGetValue("Genre", out string? genre))
                        bpm = EstimateBpmFromGenre(genre);
                    else
                        // Default to 128 BPM for electronic music
                        bpm = 128;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error processing audio: {ex.Message}");

            // Set default values if processing fails
            SetDefaultFeatures(ref bpm, ref rmsEnergy, ref zeroCrossingRate, ref spectralCentroid,
                ref spectralFlux, ref spectralRolloff, ref spectralFlatness,
                ref bassPresence, ref midPresence, ref highPresence,
                ref rhythmStrength, ref rhythmRegularity, ref onsetDensity,
                ref waveformData, ref spectralData, ref mfccCoefficients,
                ref beatHistogram, ref energyEnvelope);
        }

        // Create and return the AudioFeatures object with all properties initialized
        return new AudioFeatures
        {
            FilePath = filePath,
            Bpm = bpm,
            RmsEnergy = rmsEnergy,
            ZeroCrossingRate = zeroCrossingRate,
            SpectralCentroid = spectralCentroid,
            SpectralFlux = spectralFlux,
            SpectralRolloff = spectralRolloff,
            SpectralFlatness = spectralFlatness,
            BassPresence = bassPresence,
            MidPresence = midPresence,
            HighPresence = highPresence,
            RhythmStrength = rhythmStrength,
            RhythmRegularity = rhythmRegularity,
            OnsetDensity = onsetDensity,
            WaveformData = waveformData,
            SpectralData = spectralData,
            MfccCoefficients = mfccCoefficients,
            BeatHistogram = beatHistogram,
            EnergyEnvelope = energyEnvelope,
            Metadata = metadata
        };
    }

    /// <summary>
    ///     Estimates BPM based on genre
    /// </summary>
    /// <param name="genre">Genre string</param>
    /// <returns>Estimated BPM</returns>
    private float EstimateBpmFromGenre(string genre)
    {
        genre = genre.ToLowerInvariant();

        if (genre.Contains("house") || genre.Contains("dance") || genre.Contains("edm"))
            return 128;

        if (genre.Contains("techno"))
            return 130;

        if (genre.Contains("trance"))
            return 138;

        if (genre.Contains("drum and bass") || genre.Contains("dnb") || genre.Contains("jungle"))
            return 174;

        if (genre.Contains("dubstep"))
            return 140;

        if (genre.Contains("hip hop") || genre.Contains("rap"))
            return 95;

        if (genre.Contains("rock"))
            return 120;

        if (genre.Contains("metal"))
            return 140;

        if (genre.Contains("jazz"))
            return 100;

        if (genre.Contains("ambient") || genre.Contains("chill"))
            return 85;

        // Default for electronic music
        return 128;
    }

    /// <summary>
    ///     Calculates basic audio features
    /// </summary>
    /// <param name="buffer">Audio buffer</param>
    /// <param name="sampleRate">Sample rate</param>
    /// <param name="rmsEnergy">RMS energy output</param>
    /// <param name="zeroCrossingRate">Zero crossing rate output</param>
    /// <param name="energyEnvelope">Energy envelope output</param>
    /// <param name="bassPresence">Bass presence output</param>
    /// <param name="midPresence">Mid presence output</param>
    /// <param name="highPresence">High presence output</param>
    private void CalculateBasicFeatures(float[] buffer, int sampleRate, ref float rmsEnergy,
        ref float zeroCrossingRate, ref float[] energyEnvelope,
        ref float bassPresence, ref float midPresence, ref float highPresence)
    {
        // Calculate RMS energy
        float sumSquared = 0;
        for (var i = 0; i < buffer.Length; i++) sumSquared += buffer[i] * buffer[i];
        rmsEnergy = (float)Math.Sqrt(sumSquared / buffer.Length);

        // Calculate zero-crossing rate
        var zeroCrossings = 0;
        for (var i = 1; i < buffer.Length; i++)
            if ((buffer[i] >= 0 && buffer[i - 1] < 0) || (buffer[i] < 0 && buffer[i - 1] >= 0))
                zeroCrossings++;

        zeroCrossingRate = (float)zeroCrossings / buffer.Length;

        // Calculate energy envelope
        var envelopeSize = 1000; // Adjust as needed
        energyEnvelope = new float[envelopeSize];
        int samplesPerEnvelopePoint = buffer.Length / envelopeSize;

        for (var i = 0; i < envelopeSize; i++)
        {
            int startIdx = i * samplesPerEnvelopePoint;
            int endIdx = Math.Min(startIdx + samplesPerEnvelopePoint, buffer.Length);

            float sum = 0;
            for (int j = startIdx; j < endIdx; j++) sum += Math.Abs(buffer[j]);

            energyEnvelope[i] = sum / (endIdx - startIdx);
        }

        // Calculate frequency band energy using FFT
        CalculateFrequencyBandEnergyFFT(buffer, sampleRate, ref bassPresence,
            ref midPresence, ref highPresence);
    }

    /// <summary>
    ///     Calculates energy in different frequency bands using FFT
    /// </summary>
    /// <param name="buffer">Audio buffer</param>
    /// <param name="sampleRate">Sample rate</param>
    /// <param name="bassPresence">Bass presence output</param>
    /// <param name="midPresence">Mid presence output</param>
    /// <param name="highPresence">High presence output</param>
    private void CalculateFrequencyBandEnergyFFT(float[] buffer, int sampleRate,
        ref float bassPresence, ref float midPresence, ref float highPresence)
    {
        const int fftSize = 2048;
        int hopSize = fftSize / 2;
        int numFrames = Math.Max(1, (buffer.Length - fftSize) / hopSize + 1);

        float totalBassEnergy = 0;
        float totalMidEnergy = 0;
        float totalHighEnergy = 0;
        float totalEnergy = 0;

        for (int frame = 0; frame < numFrames; frame++)
        {
            int startIdx = frame * hopSize;
            if (startIdx + fftSize > buffer.Length)
                break;

            // Extract frame and apply Hamming window
            var frameData = new Complex[fftSize];
            for (int i = 0; i < fftSize; i++)
            {
                double window = 0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (fftSize - 1));
                frameData[i] = new Complex(buffer[startIdx + i] * window, 0);
            }

            // Perform FFT
            Fourier.Forward(frameData, FourierOptions.Asymmetric);

            // Calculate magnitude spectrum and energy in frequency bands
            // Bass: 20-250 Hz, Mid: 250-4000 Hz, High: 4000-20000 Hz
            int bassMaxBin = (int)(250.0 * fftSize / sampleRate);
            int midMaxBin = (int)(4000.0 * fftSize / sampleRate);
            int highMaxBin = Math.Min(fftSize / 2, (int)(20000.0 * fftSize / sampleRate));

            for (int i = 0; i < highMaxBin; i++)
            {
                double magnitude = frameData[i].Magnitude;
                double energy = magnitude * magnitude;

                if (i < bassMaxBin)
                    totalBassEnergy += (float)energy;
                else if (i < midMaxBin)
                    totalMidEnergy += (float)energy;
                else
                    totalHighEnergy += (float)energy;

                totalEnergy += (float)energy;
            }
        }

        // Normalize by total energy
        if (totalEnergy > 0)
        {
            bassPresence = totalBassEnergy / totalEnergy;
            midPresence = totalMidEnergy / totalEnergy;
            highPresence = totalHighEnergy / totalEnergy;
        }
        else
        {
            bassPresence = 0.33f;
            midPresence = 0.33f;
            highPresence = 0.33f;
        }
    }

    /// <summary>
    ///     Calculates spectral features using FFT
    /// </summary>
    /// <param name="buffer">Audio buffer</param>
    /// <param name="sampleRate">Sample rate</param>
    /// <param name="spectralCentroid">Spectral centroid output</param>
    /// <param name="spectralFlux">Spectral flux output</param>
    /// <param name="spectralRolloff">Spectral rolloff output</param>
    /// <param name="spectralFlatness">Spectral flatness output</param>
    /// <param name="spectralData">Spectral data output</param>
    /// <param name="mfccCoefficients">MFCC coefficients output</param>
    private void CalculateSpectralFeaturesFFT(float[] buffer, int sampleRate,
        ref float spectralCentroid, ref float spectralFlux, ref float spectralRolloff,
        ref float spectralFlatness, ref float[] spectralData, ref float[] mfccCoefficients)
    {
        const int fftSize = 2048;
        int hopSize = fftSize / 2;
        int numFrames = Math.Max(1, (buffer.Length - fftSize) / hopSize + 1);

        float sumCentroid = 0;
        float sumFlux = 0;
        float sumRolloff = 0;
        float sumFlatness = 0;
        int validFrames = 0;

        // Store average magnitude spectrum for spectral data
        var avgSpectrum = new float[fftSize / 2];
        float[] previousMagnitude = new float[fftSize / 2];

        // For MFCC calculation
        const int numMelFilters = 26;
        const int numMfccCoeffs = 13;
        var melFilterBank = CreateMelFilterBank(numMelFilters, fftSize, sampleRate);
        var mfccAccumulator = new float[numMfccCoeffs];

        for (int frame = 0; frame < numFrames; frame++)
        {
            int startIdx = frame * hopSize;
            if (startIdx + fftSize > buffer.Length)
                break;

            // Extract frame and apply Hamming window
            var frameData = new Complex[fftSize];
            for (int i = 0; i < fftSize; i++)
            {
                double window = 0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (fftSize - 1));
                frameData[i] = new Complex(buffer[startIdx + i] * window, 0);
            }

            // Perform FFT
            Fourier.Forward(frameData, FourierOptions.Asymmetric);

            // Calculate magnitude spectrum
            var magnitude = new float[fftSize / 2];
            for (int i = 0; i < fftSize / 2; i++)
            {
                magnitude[i] = (float)frameData[i].Magnitude;
                avgSpectrum[i] += magnitude[i];
            }

            // Calculate spectral centroid
            float weightedSum = 0;
            float magnitudeSum = 0;
            for (int i = 0; i < magnitude.Length; i++)
            {
                float frequency = i * sampleRate / (float)fftSize;
                weightedSum += frequency * magnitude[i];
                magnitudeSum += magnitude[i];
            }
            if (magnitudeSum > 0)
                sumCentroid += weightedSum / magnitudeSum;

            // Calculate spectral flux (difference from previous frame)
            if (frame > 0)
            {
                float flux = 0;
                for (int i = 0; i < magnitude.Length; i++)
                {
                    float diff = magnitude[i] - previousMagnitude[i];
                    flux += diff * diff;
                }
                sumFlux += (float)Math.Sqrt(flux);
            }

            // Calculate spectral rolloff (frequency below which 85% of energy is contained)
            float targetEnergy = magnitudeSum * 0.85f;
            float cumulativeEnergy = 0;
            int rolloffBin = 0;
            for (int i = 0; i < magnitude.Length; i++)
            {
                cumulativeEnergy += magnitude[i];
                if (cumulativeEnergy >= targetEnergy)
                {
                    rolloffBin = i;
                    break;
                }
            }
            sumRolloff += rolloffBin * sampleRate / (float)fftSize;

            // Calculate spectral flatness (geometric mean / arithmetic mean)
            double geometricMean = 0;
            double arithmeticMean = 0;
            int count = 0;
            for (int i = 0; i < magnitude.Length; i++)
            {
                if (magnitude[i] > 1e-10f)
                {
                    geometricMean += Math.Log(magnitude[i]);
                    arithmeticMean += magnitude[i];
                    count++;
                }
            }
            if (count > 0)
            {
                geometricMean = Math.Exp(geometricMean / count);
                arithmeticMean /= count;
                if (arithmeticMean > 0)
                    sumFlatness += (float)(geometricMean / arithmeticMean);
            }

            // Calculate MFCC for this frame
            var melSpectrum = new float[numMelFilters];
            for (int i = 0; i < numMelFilters; i++)
            {
                for (int j = 0; j < fftSize / 2; j++)
                    melSpectrum[i] += magnitude[j] * melFilterBank[i, j];

                // Take log
                melSpectrum[i] = (float)Math.Log(Math.Max(melSpectrum[i], 1e-10f));
            }

            // Apply DCT to get MFCC coefficients
            for (int i = 0; i < numMfccCoeffs; i++)
            {
                float sum = 0;
                for (int j = 0; j < numMelFilters; j++)
                    sum += melSpectrum[j] * (float)Math.Cos(Math.PI * i * (j + 0.5) / numMelFilters);
                mfccAccumulator[i] += sum;
            }

            Array.Copy(magnitude, previousMagnitude, magnitude.Length);
            validFrames++;
        }

        // Average the features
        if (validFrames > 0)
        {
            spectralCentroid = sumCentroid / validFrames;
            spectralFlux = sumFlux / Math.Max(1, validFrames - 1);
            spectralRolloff = sumRolloff / validFrames;
            spectralFlatness = sumFlatness / validFrames;

            for (int i = 0; i < avgSpectrum.Length; i++)
                avgSpectrum[i] /= validFrames;

            for (int i = 0; i < numMfccCoeffs; i++)
                mfccAccumulator[i] /= validFrames;
        }

        // Downsample spectral data for storage
        spectralData = DownsampleArray(avgSpectrum, 1000);
        mfccCoefficients = mfccAccumulator;
    }

    /// <summary>
    ///     Creates a Mel filter bank for MFCC calculation
    /// </summary>
    /// <param name="numFilters">Number of Mel filters</param>
    /// <param name="fftSize">FFT size</param>
    /// <param name="sampleRate">Sample rate</param>
    /// <returns>Mel filter bank matrix</returns>
    private float[,] CreateMelFilterBank(int numFilters, int fftSize, int sampleRate)
    {
        float minMel = HzToMel(0);
        float maxMel = HzToMel(sampleRate / 2.0f);
        var melPoints = new float[numFilters + 2];

        for (int i = 0; i < melPoints.Length; i++)
            melPoints[i] = minMel + (maxMel - minMel) * i / (melPoints.Length - 1);

        var hzPoints = new float[melPoints.Length];
        for (int i = 0; i < melPoints.Length; i++)
            hzPoints[i] = MelToHz(melPoints[i]);

        var binPoints = new int[melPoints.Length];
        for (int i = 0; i < melPoints.Length; i++)
            binPoints[i] = (int)Math.Floor((fftSize + 1) * hzPoints[i] / sampleRate);

        var filterBank = new float[numFilters, fftSize / 2];
        for (int i = 0; i < numFilters; i++)
        {
            int start = binPoints[i];
            int center = binPoints[i + 1];
            int end = binPoints[i + 2];

            for (int j = start; j < center; j++)
                if (center > start)
                    filterBank[i, j] = (float)(j - start) / (center - start);

            for (int j = center; j < end; j++)
                if (end > center)
                    filterBank[i, j] = (float)(end - j) / (end - center);
        }

        return filterBank;
    }

    /// <summary>
    ///     Converts frequency in Hz to Mel scale
    /// </summary>
    /// <param name="hz">Frequency in Hz</param>
    /// <returns>Frequency in Mel scale</returns>
    private float HzToMel(float hz) => 2595.0f * (float)Math.Log10(1 + hz / 700.0f);

    /// <summary>
    ///     Converts frequency in Mel scale to Hz
    /// </summary>
    /// <param name="mel">Frequency in Mel scale</param>
    /// <returns>Frequency in Hz</returns>
    private float MelToHz(float mel) => 700.0f * ((float)Math.Pow(10, mel / 2595.0f) - 1);

    /// <summary>
    ///     Calculates rhythm features
    /// </summary>
    /// <param name="buffer">Audio buffer</param>
    /// <param name="rhythmStrength">Rhythm strength output</param>
    /// <param name="rhythmRegularity">Rhythm regularity output</param>
    /// <param name="onsetDensity">Onset density output</param>
    /// <param name="beatHistogram">Beat histogram output</param>
    private void CalculateRhythmFeatures(float[] buffer, ref float rhythmStrength,
        ref float rhythmRegularity, ref float onsetDensity,
        ref float[] beatHistogram)
    {
        // In a real implementation, we would use more sophisticated algorithms
        // For this simplified version, we'll use approximations

        // Calculate onset detection function
        float[] onsetFunction = CalculateOnsetFunction(buffer);

        // Calculate rhythm strength based on variance of onset function
        rhythmStrength = CalculateVariance(onsetFunction);

        // Calculate rhythm regularity based on autocorrelation of onset function
        rhythmRegularity = CalculateRhythmRegularity(onsetFunction);

        // Calculate onset density
        onsetDensity = CalculateOnsetDensity(onsetFunction);

        // Create beat histogram (simplified)
        beatHistogram = new float[100]; // 100 BPM bins from 60-160 BPM
        for (var i = 0; i < beatHistogram.Length; i++)
        {
            float bpm = 60 + i;
            float distance = Math.Abs(bpm - 120); // Assuming 120 BPM as default
            beatHistogram[i] = (float)Math.Exp(-distance * distance / 100);
        }
    }

    /// <summary>
    ///     Calculates an onset detection function
    /// </summary>
    /// <param name="buffer">Audio buffer</param>
    /// <returns>Onset detection function</returns>
    private float[] CalculateOnsetFunction(float[] buffer)
    {
        // Simplified onset detection function based on amplitude changes
        var windowSize = 1024;
        var hopSize = 512;
        int numFrames = (buffer.Length - windowSize) / hopSize + 1;

        var onsetFunction = new float[numFrames];

        for (var i = 0; i < numFrames; i++)
        {
            int startIdx = i * hopSize;
            float energy = 0;

            for (var j = 0; j < windowSize; j++)
                if (startIdx + j < buffer.Length)
                    energy += buffer[startIdx + j] * buffer[startIdx + j];

            onsetFunction[i] = energy;
        }

        // Calculate difference
        for (int i = numFrames - 1; i > 0; i--) onsetFunction[i] = Math.Max(0, onsetFunction[i] - onsetFunction[i - 1]);
        onsetFunction[0] = 0;

        return onsetFunction;
    }

    /// <summary>
    ///     Calculates variance of an array
    /// </summary>
    /// <param name="array">Input array</param>
    /// <returns>Variance</returns>
    private float CalculateVariance(float[] array)
    {
        float mean = array.Average();
        float sumSquaredDiff = 0;

        for (var i = 0; i < array.Length; i++)
        {
            float diff = array[i] - mean;
            sumSquaredDiff += diff * diff;
        }

        return sumSquaredDiff / array.Length;
    }

    /// <summary>
    ///     Calculates rhythm regularity based on autocorrelation
    /// </summary>
    /// <param name="onsetFunction">Onset detection function</param>
    /// <returns>Rhythm regularity measure</returns>
    private float CalculateRhythmRegularity(float[] onsetFunction)
    {
        // Simplified rhythm regularity based on autocorrelation
        int maxLag = onsetFunction.Length / 3;
        var autocorr = new float[maxLag];

        for (var lag = 0; lag < maxLag; lag++)
        {
            float sum = 0;
            for (var i = 0; i < onsetFunction.Length - lag; i++) sum += onsetFunction[i] * onsetFunction[i + lag];
            autocorr[lag] = sum;
        }

        // Normalize
        if (autocorr[0] > 0)
            for (var i = 0; i < maxLag; i++)
                autocorr[i] /= autocorr[0];

        // Find peaks
        var peaks = new List<int>();
        for (var i = 1; i < maxLag - 1; i++)
            if (autocorr[i] > autocorr[i - 1] && autocorr[i] > autocorr[i + 1])
                peaks.Add(i);

        // Calculate regularity based on peak heights
        float regularity = 0;
        if (peaks.Count > 0)
        {
            float sumPeakHeights = 0;
            foreach (int peak in peaks) sumPeakHeights += autocorr[peak];
            regularity = sumPeakHeights / peaks.Count;
        }

        return regularity;
    }

    /// <summary>
    ///     Calculates onset density
    /// </summary>
    /// <param name="onsetFunction">Onset detection function</param>
    /// <returns>Onset density measure</returns>
    private float CalculateOnsetDensity(float[] onsetFunction)
    {
        // Count onsets (peaks in onset function)
        var onsetCount = 0;
        float threshold = onsetFunction.Average() * 1.5f;

        for (var i = 1; i < onsetFunction.Length - 1; i++)
            if (onsetFunction[i] > threshold &&
                onsetFunction[i] > onsetFunction[i - 1] &&
                onsetFunction[i] > onsetFunction[i + 1])
                onsetCount++;

        // Calculate density (onsets per second)
        // Assuming 44100 Hz sample rate, 512 hop size
        float durationSeconds = onsetFunction.Length * 512 / 44100f;
        return onsetCount / durationSeconds;
    }

    /// <summary>
    ///     Detects BPM from audio buffer
    /// </summary>
    /// <param name="buffer">Audio buffer</param>
    /// <param name="sampleRate">Sample rate</param>
    /// <returns>Detected BPM</returns>
    private float DetectBpm(float[] buffer, int sampleRate)
    {
        try
        {
            // Simplified BPM detection
            // In a real implementation, we would use more sophisticated algorithms

            // Calculate onset function
            float[] onsetFunction = CalculateOnsetFunction(buffer);

            if (onsetFunction.Length < 2) return 0; // Not enough data

            // Calculate autocorrelation
            var minBpm = 60;
            var maxBpm = 180;
            int minLag = sampleRate * 60 / (maxBpm * 512); // Convert BPM to lag in frames
            int maxLag = sampleRate * 60 / (minBpm * 512);
            maxLag = Math.Min(maxLag, onsetFunction.Length / 2);

            if (minLag >= maxLag || minLag < 1) return 0; // Invalid lag range

            var autocorr = new float[maxLag - minLag + 1];

            for (int lag = minLag; lag <= maxLag; lag++)
            {
                float sum = 0;
                for (var i = 0; i < onsetFunction.Length - lag; i++) sum += onsetFunction[i] * onsetFunction[i + lag];
                autocorr[lag - minLag] = sum;
            }

            // Find peak
            var peakLag = 0;
            float peakValue = 0;

            for (var i = 0; i < autocorr.Length; i++)
                if (autocorr[i] > peakValue)
                {
                    peakValue = autocorr[i];
                    peakLag = i + minLag;
                }

            if (peakLag == 0) return 0; // No peak found

            // Convert lag to BPM
            float bpm = sampleRate * 60f / (peakLag * 512);

            // Ensure BPM is in reasonable range
            if (bpm < minBpm || bpm > maxBpm) return 0; // BPM outside reasonable range

            return bpm;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in BPM detection: {ex.Message}");
            return 0; // Return 0 to indicate failure
        }
    }

    /// <summary>
    ///     Downsamples an array to a specified length
    /// </summary>
    /// <param name="input">Input array</param>
    /// <param name="targetLength">Target length</param>
    /// <returns>Downsampled array</returns>
    private float[] DownsampleArray(float[] input, int targetLength)
    {
        if (input.Length <= targetLength) return input;

        var output = new float[targetLength];
        double step = (double)input.Length / targetLength;

        for (var i = 0; i < targetLength; i++)
        {
            var idx = (int)(i * step);
            output[i] = input[idx];
        }

        return output;
    }

    /// <summary>
    ///     Sets default feature values when processing fails
    /// </summary>
    private void SetDefaultFeatures(ref float bpm, ref float rmsEnergy, ref float zeroCrossingRate,
        ref float spectralCentroid, ref float spectralFlux,
        ref float spectralRolloff, ref float spectralFlatness,
        ref float bassPresence, ref float midPresence, ref float highPresence,
        ref float rhythmStrength, ref float rhythmRegularity, ref float onsetDensity,
        ref float[] waveformData, ref float[] spectralData, ref float[] mfccCoefficients,
        ref float[] beatHistogram, ref float[] energyEnvelope)
    {
        // Set default values for essential features
        if (bpm <= 0) bpm = 128; // Default to 128 BPM for electronic music
        rmsEnergy = 0.5f;
        zeroCrossingRate = 0.1f;
        spectralCentroid = 1000;
        spectralFlux = 0.1f;
        spectralRolloff = 5000;
        spectralFlatness = 0.5f;
        bassPresence = 0.5f;
        midPresence = 0.5f;
        highPresence = 0.5f;
        rhythmStrength = 0.5f;
        rhythmRegularity = 0.5f;
        onsetDensity = 1.0f;

        // Create default arrays
        waveformData = new float[1000];
        spectralData = new float[1000];
        mfccCoefficients = new float[13];
        beatHistogram = new float[100];
        energyEnvelope = new float[1000];
    }
}