using System;
using Cerulion.Util.Assertion;
using OpenTK.Graphics.OpenGL;

namespace Cerulion.Render.OpenGL.Buffer.Array;

public abstract class ArrayBufferObject<T> : BufferObject<T> where T : struct
{
    protected override BufferTarget Target => BufferTarget.ArrayBuffer;
    protected abstract BufferUsageHint Hint { get; }

    private IntPtr m_ptr;
    private bool m_initialized;
    private int m_uploadedSize;

    protected unsafe ArrayBufferObject(string objectLabel, int capacity = DefaultCapacity) : base(objectLabel, capacity)
    {
        fixed (T* ptr = &Data.Data[0])
        {
            m_ptr = (IntPtr)ptr;
        }
    }

    protected override void PerformUpload()
    {
        AssertBound();
        m_initialized = true;
        m_uploadedSize = BytesPerElement * Data.Length;
        GL.BufferData(Target, m_uploadedSize, Data.Data, Hint);
    }

    /// <summary>
    /// An upload writes into the buffer that is bound at that moment, so uploading
    /// an unbound buffer silently fills a different one and leaves this one without
    /// storage. The VAO built from it then points its attributes at nothing, which
    /// a driver either draws as garbage or crashes on, so the mistake is reported
    /// here instead.
    /// </summary>
    private protected void AssertBound()
    {
        GetPName binding = Target == BufferTarget.ArrayBuffer
            ? GetPName.ArrayBufferBinding
            : GetPName.ElementArrayBufferBinding;

        Assert.Precondition(GL.GetInteger(binding) == BufferId,
            $"Buffer '{Label}' has to be bound before it is uploaded");
    }

    protected override void PerformUploadCapacity()
    {
        AssertBound();
        m_initialized = true;
        m_uploadedSize = BytesPerElement * Data.Capacity;
        GL.BufferData(Target, m_uploadedSize, Data.Data, Hint);
    }

    protected unsafe override bool BufferSubData(int index, int length)
    {
        if (!Uploaded || !m_initialized)
        {
            Uploaded = false;
            return false;
        }

        fixed (T* buffer = &Data.Data[0])
        {
            var ptr = (IntPtr)buffer;
            // If the underlying array was resized then the new array needs to be uploaded
            // This should be handled with BufferObject.UploadIfNeeded
            if (ptr != m_ptr)
            {
                m_ptr = ptr;
                Uploaded = false;
                return false;
            }

            IntPtr offset = new(BytesPerElement * index);
            int size = BytesPerElement * length;

            Assert.Precondition(m_uploadedSize >= offset + size, "Offset and size are out of bounds for the GPU");
            // This shouldn't happen and should be handled upstream but never upload out of range for the GPU.
            if (m_uploadedSize < offset + size)
                return false;

            GL.BufferSubData(Target, offset, size, ptr + (BytesPerElement * index));
        }
        return true;
    }
}
