namespace Foreman.Application.Domain.Wells;

public sealed class WeatherInfo
{
    public string Current { get; set; } = "";

    public string Next { get; set; } = "";

    public int RainIntensity { get; set; }

    public int RainThisYear { get; set; }
}
