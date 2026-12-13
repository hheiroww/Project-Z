Imports System.ComponentModel
Imports System.Runtime.InteropServices
Imports Microsoft.Xna.Framework

Namespace Windows.Composition
    ''' <summary>Presents a premultiplied GPU frame to an existing layered Win32 window.</summary>
    Public NotInheritable Class LayeredWindowFrame
        Implements IDisposable

        Private dc, bitmap, originalBitmap, bits As IntPtr
        Private buffer As Integer()
        Private bitmapWidth, bitmapHeight As Integer

        Public Sub Present(hwnd As IntPtr, pixels As Color(), width As Integer, height As Integer, Optional opacity As Byte = Byte.MaxValue)
            ArgumentNullException.ThrowIfNull(pixels)
            If width <= 0 OrElse height <= 0 OrElse pixels.LongLength <> CLng(width) * height Then
                Throw New ArgumentException("Frame dimensions do not match the pixel buffer.", NameOf(pixels))
            End If
            If width <> bitmapWidth OrElse height <> bitmapHeight Then Allocate(width, height)
            For index = 0 To buffer.Length - 1
                Dim value = pixels(index).PackedValue
                Dim bgra = (value And &HFF00FF00UI) Or ((value And &HFFUI) << 16) Or ((value >> 16) And &HFFUI)
                buffer(index) = CInt(bgra And &H7FFFFFFFUI)
                If (bgra And &H80000000UI) <> 0 Then buffer(index) = buffer(index) Or Integer.MinValue
            Next
            Marshal.Copy(buffer, 0, bits, buffer.Length)
            UpdateFrame(hwnd, opacity)
        End Sub

        ''' <summary>Changes the opacity of the last uploaded frame without another GPU readback.</summary>
        Public Sub SetOpacity(hwnd As IntPtr, opacity As Byte)
            If dc = IntPtr.Zero Then Return
            Dim bounds As WindowBounds
            If Not GetWindowRect(hwnd, bounds) OrElse bounds.Right - bounds.Left <> bitmapWidth OrElse
                bounds.Bottom - bounds.Top <> bitmapHeight Then Return
            UpdateFrame(hwnd, opacity)
        End Sub

        Private Sub UpdateFrame(hwnd As IntPtr, opacity As Byte)
            Dim source As New NativePoint()
            Dim size As New NativeSize With {.Width = bitmapWidth, .Height = bitmapHeight}
            Dim blend As New BlendFunction With {.SourceConstantAlpha = opacity, .AlphaFormat = 1}
            If Not UpdateLayeredWindow(hwnd, IntPtr.Zero, IntPtr.Zero, size, dc, source, 0, blend, 2) Then
                Throw New Win32Exception(Marshal.GetLastWin32Error(), "Could not present the Project-Z frame.")
            End If
        End Sub

        Private Sub Allocate(width As Integer, height As Integer)
            ReleaseDib()
            dc = CreateCompatibleDC(IntPtr.Zero)
            If dc = IntPtr.Zero Then Throw New Win32Exception(Marshal.GetLastWin32Error(), "Could not allocate the Project-Z presentation device context.")
            Dim header As New BitmapHeader With {.Size = CUInt(Marshal.SizeOf(Of BitmapHeader)()), .Width = width, .Height = -height, .Planes = 1US, .BitCount = 32US}
            bitmap = CreateDIBSection(dc, header, 0, bits, IntPtr.Zero, 0)
            If bitmap = IntPtr.Zero Then
                Dim errorCode = Marshal.GetLastWin32Error()
                ReleaseDib()
                Throw New Win32Exception(errorCode, "Could not allocate the Project-Z presentation bitmap.")
            End If
            originalBitmap = SelectObject(dc, bitmap)
            If originalBitmap = IntPtr.Zero OrElse originalBitmap = New IntPtr(-1) Then
                Dim errorCode = Marshal.GetLastWin32Error()
                originalBitmap = IntPtr.Zero
                ReleaseDib()
                Throw New Win32Exception(errorCode, "Could not select the Project-Z presentation bitmap.")
            End If
            bitmapWidth = width : bitmapHeight = height
            buffer = New Integer(width * height - 1) {}
        End Sub

        Private Sub ReleaseDib()
            If originalBitmap <> IntPtr.Zero Then SelectObject(dc, originalBitmap)
            If bitmap <> IntPtr.Zero Then DeleteObject(bitmap)
            If dc <> IntPtr.Zero Then DeleteDC(dc)
            originalBitmap = IntPtr.Zero : bitmap = IntPtr.Zero : dc = IntPtr.Zero : bits = IntPtr.Zero
            bitmapWidth = 0 : bitmapHeight = 0 : buffer = Nothing
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            ReleaseDib()
        End Sub

        <StructLayout(LayoutKind.Sequential)>
        Private Structure NativePoint
            Public X, Y As Integer
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure NativeSize
            Public Width, Height As Integer
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure WindowBounds
            Public Left, Top, Right, Bottom As Integer
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure BitmapHeader
            Public Size As UInteger
            Public Width, Height As Integer
            Public Planes, BitCount As UShort
            Public Compression, SizeImage As UInteger
            Public XResolution, YResolution As Integer
            Public ColorsUsed, ImportantColors As UInteger
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure BlendFunction
            Public BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat As Byte
        End Structure

        <DllImport("gdi32.dll", SetLastError:=True)>
        Private Shared Function CreateCompatibleDC(hdc As IntPtr) As IntPtr
        End Function

        <DllImport("gdi32.dll", SetLastError:=True)>
        Private Shared Function CreateDIBSection(hdc As IntPtr, ByRef header As BitmapHeader, usage As UInteger, ByRef bits As IntPtr, section As IntPtr, offset As UInteger) As IntPtr
        End Function

        <DllImport("gdi32.dll")>
        Private Shared Function SelectObject(hdc As IntPtr, value As IntPtr) As IntPtr
        End Function

        <DllImport("gdi32.dll")>
        Private Shared Function DeleteObject(value As IntPtr) As Boolean
        End Function

        <DllImport("gdi32.dll")>
        Private Shared Function DeleteDC(hdc As IntPtr) As Boolean
        End Function

        <DllImport("user32.dll")>
        Private Shared Function GetWindowRect(hwnd As IntPtr, ByRef bounds As WindowBounds) As Boolean
        End Function

        <DllImport("user32.dll", SetLastError:=True)>
        Private Shared Function UpdateLayeredWindow(hwnd As IntPtr, destinationDC As IntPtr, destination As IntPtr, ByRef size As NativeSize,
            sourceDC As IntPtr, ByRef source As NativePoint, colorKey As UInteger, ByRef blend As BlendFunction, flags As UInteger) As Boolean
        End Function
    End Class
End Namespace
