using System.IO;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WaterReminder.App;

/// <summary>
/// 可播 GIF 的 Image：WPF 自带解码器只给帧不给播放，这里用帧元数据里的延迟自建帧计时器。
/// repeat=true 循环播放；false 单次播放并停住末帧。Load 失败返回 false，由调用方走回退视觉。
/// </summary>
public sealed class GifImage : Image
{
    private static readonly TimeSpan DefaultFrameDelay = TimeSpan.FromMilliseconds(100);

    private List<(BitmapSource Frame, TimeSpan Delay)>? _frames;
    private DispatcherTimer? _timer;
    private int _index;
    private bool _repeat;

    public GifImage()
    {
        // 素材源是 240/220/132 像素，球只有 44–64 DIP，必走缩小采样。
        // 默认 Linear 缩这么小会糊，Fant（HighQuality）是 WPF 里专门为大比例缩放准备的重采样。
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(this, System.Windows.Media.BitmapScalingMode.HighQuality);
    }

    /// <summary>从 pack URI 解码 GIF 全部帧。文件缺失/损坏返回 false（不抛、不阻断启动）。</summary>
    public bool Load(Uri packUri, bool repeat)
    {
        Stop();
        _frames = null;
        try
        {
            var stream = System.Windows.Application.GetResourceStream(packUri)?.Stream;
            if (stream is null)
                return false;

            var decoder = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frames = new List<(BitmapSource Frame, TimeSpan Delay)>();
            foreach (var frame in decoder.Frames)
            {
                frame.Freeze();
                frames.Add((frame, ReadFrameDelay(frame)));
            }
            if (frames.Count == 0)
                return false;

            _frames = frames;
            _repeat = repeat;
            _index = 0;
            Source = frames[0].Frame;
            return true;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or System.IO.FileFormatException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>开始/继续播放。单帧 GIF 无需计时器。</summary>
    public void Start()
    {
        if (_frames is null || _frames.Count <= 1)
            return;
        Stop();
        _timer = new DispatcherTimer { Interval = _frames[_index].Delay };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    /// <summary>停止播放并释放帧计时器（离开提醒态必须调用，避免隐藏状态空耗）。</summary>
    public void Stop()
    {
        if (_timer is null)
            return;
        _timer.Stop();
        _timer.Tick -= OnTick;
        _timer = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_frames is null)
            return;

        var next = _index + 1;
        if (next >= _frames.Count)
        {
            if (!_repeat)
            {
                Stop();             // 单次播放：停住末帧
                return;
            }
            next = 0;
        }

        _index = next;
        Source = _frames[_index].Frame;
        if (_timer is not null)
            _timer.Interval = _frames[_index].Delay;
    }

    /// <summary>读帧延迟（grctlext/Delay，单位 1/100 秒；缺失或为 0 按 100ms 默认值）。</summary>
    private static TimeSpan ReadFrameDelay(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata meta
                && meta.GetQuery("/grctlext/Delay") is ushort hundredths
                && hundredths > 0)
                return TimeSpan.FromMilliseconds(hundredths * 10);
        }
        catch (NotSupportedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        return DefaultFrameDelay;
    }
}
