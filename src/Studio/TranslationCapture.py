import sys,json,time,ctypes
from ctypes import wintypes
import asyncio
import numpy as np
class WindowCamera:
    def __init__(self,hwnd):
        from winrt.windows.graphics.capture.interop import create_for_window
        from winrt.windows.graphics.capture import Direct3D11CaptureFramePool
        from winrt.windows.graphics.directx.direct3d11.interop import create_direct3d11_device
        from winrt.windows.graphics.directx import DirectXPixelFormat
        self.item=create_for_window(hwnd)
        self.device=create_direct3d11_device()
        self.pool=Direct3D11CaptureFramePool.create_free_threaded(self.device,DirectXPixelFormat.B8_G8_R8_A8_UINT_NORMALIZED,2,self.item.size)
        self.session=self.pool.create_capture_session(self.item)
        self.session.is_cursor_capture_enabled=False
        self.session.start_capture()
        self.last=None
    async def grab(self,x,y,w,h):
        from winrt.windows.graphics.imaging import SoftwareBitmap
        from winrt.windows.storage.streams import Buffer
        for _ in range(60):
            frame=self.pool.try_get_next_frame()
            if frame is None:
                if self.last is not None:break
                await asyncio.sleep(.025)
                continue
            try:
                bitmap=await SoftwareBitmap.create_copy_from_surface_async(frame.surface)
                try:
                    width,height=bitmap.pixel_width,bitmap.pixel_height
                    buf=Buffer(width*height*4)
                    bitmap.copy_to_buffer(buf)
                    self.last=np.frombuffer(buf,dtype=np.uint8).reshape((height,width,4)).copy()
                finally:bitmap.close()
            finally:frame.close()
            break
        if self.last is None:raise RuntimeError("Окно недоступно")
        return self.last[y:y+h,x:x+w]
    def release(self):
        self.session.close()
        self.pool.close()
        self.device.close()

camera=None
previous=None
for line in sys.stdin:
    backend,monitor,x,y,w,h=json.loads(line)
    if backend=="window":
        if previous!=(monitor,w,h):
            if camera is not None:camera.release()
            camera=WindowCamera(monitor)
            previous=(monitor,w,h)
        frame=asyncio.run(camera.grab(x,y,w,h))
        if frame.shape!=(h,w,4):raise RuntimeError("Размер окна изменился")
        sys.stdout.buffer.write(np.ascontiguousarray(frame).tobytes())
        sys.stdout.buffer.flush()
        continue
    import dxcam
    pair=next(((i,j) for i,outputs in enumerate(dxcam.__factory.outputs) for j,output in enumerate(outputs) if output.hmonitor==monitor),None)
    if pair is None:raise ValueError("Монитор недоступен")
    if previous!=(backend,pair):
        if camera is not None:camera.release()
        camera=dxcam.create(*pair,backend=backend,output_color="BGRA")
        previous=(backend,pair)
    for attempt in range(50):
        frame=camera.grab(region=(x,y,x+w,y+h),new_frame_only=False)
        if frame is not None:break
        time.sleep(0.02)
    if frame is None or frame.shape!=(h,w,4):raise RuntimeError("Неверный размер кадра")
    sys.stdout.buffer.write(np.ascontiguousarray(frame).tobytes())
    sys.stdout.buffer.flush()
if camera is not None:camera.release()
