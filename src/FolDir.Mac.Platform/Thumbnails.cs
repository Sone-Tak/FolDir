using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExploreMac.Platform;

/// <summary>クイックルックのサムネイル。</summary>
public static class Thumbnails
{
    /// <summary>縦横比を保ち、長い辺が <paramref name="pixels"/> のサムネイル。作れない項目は null。</summary>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> が取り消された。</exception>
    public static async Task<IconPixels?> CreateAsync(string path, int pixels, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixels);

        using var request = new Request(pixels);
        await Task.Run(() => request.Start(path), ct).ConfigureAwait(false);
        using var registration = ct.UnsafeRegister(static (state, token) => ((Request)state!).Cancel(token), request);
        return await request.Completion.ConfigureAwait(false);
    }

    private sealed unsafe class Request(int pixels) : IDisposable
    {
        private const nuint ThumbnailOnly = 1 << 2;

        private static readonly nint Framework = ObjC.Load("QuickLookThumbnailing");
        private static readonly nint Generator = SharedGenerator();
        private static readonly nint RequestClass = ObjC.Class("QLThumbnailGenerationRequest");
        private static readonly nint Alloc = ObjC.Sel("alloc");
        private static readonly nint Init = ObjC.Sel("initWithFileAtURL:size:scale:representationTypes:");
        private static readonly nint Generate = ObjC.Sel("generateBestRepresentationForRequest:completionHandler:");
        private static readonly nint CancelRequest = ObjC.Sel("cancelRequest:");
        private static readonly nint CGImage = ObjC.Sel("CGImage");
        private static readonly nint BlockDescriptor = Block.CreateDescriptor("v24@?0@8@16");

        private readonly TaskCompletionSource<IconPixels?> _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private nint _request;

        internal Task<IconPixels?> Completion => _completion.Task;

        private static nint SharedGenerator()
        {
            _ = Framework;
            using var pool = AutoreleasePool.Push();
            return ObjC.Retain(ObjC.Send(ObjC.Class("QLThumbnailGenerator"), ObjC.Sel("sharedGenerator")));
        }

        internal void Start(string path)
        {
            using var pool = AutoreleasePool.Push();
            _request = ObjC.SendThumbnailRequest(ObjC.Send(RequestClass, Alloc), Init,
                Foundation.Url(path), new CGSize(pixels, pixels), 1, ThumbnailOnly);
            if (_request == 0)
            {
                _completion.TrySetResult(null);
                return;
            }

            var block = new Block(
                (nint)(delegate* unmanaged[Cdecl]<Block*, nint, nint, void>)&OnCompleted,
                BlockDescriptor, GCHandle.Alloc(this));
            ObjC.Send(Generator, Generate, _request, (nint)(&block));
        }

        internal void Cancel(CancellationToken token)
        {
            if (!_completion.TrySetCanceled(token)) return;
            using var pool = AutoreleasePool.Push();
            ObjC.Send(Generator, CancelRequest, _request);
        }

        public void Dispose()
        {
            if (_request != 0) ObjC.Release(_request);
            _request = 0;
        }

        [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
        private static void OnCompleted(Block* block, nint thumbnail, nint error)
        {
            var request = Block.TakeState<Request>(block);
            try
            {
                using var pool = AutoreleasePool.Push();
                request.Complete(thumbnail);
            }
            catch (Exception e)
            {
                request._completion.TrySetException(e);
            }
        }

        private void Complete(nint thumbnail)
        {
            if (_completion.Task.IsCompleted) return;
            var image = thumbnail == 0 ? 0 : ObjC.Send(thumbnail, CGImage);
            _completion.TrySetResult(image == 0 ? null : ImageRenderer.FromCGImage(image, pixels));
        }
    }
}
