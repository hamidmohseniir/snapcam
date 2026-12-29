package com.snapcam.app.network

import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.EOFException
import java.io.IOException

/**
 * Locked SnapCam wire protocol framing:
 * [1 byte packet type][4 bytes payload length, BIG-ENDIAN][payload bytes]
 *  - 0x01 = UTF-8 JSON control message
 *  - 0x02 = H.264 Annex-B video frame (single complete access unit)
 */
object PacketFraming {
    const val TYPE_CONTROL: Byte = 0x01
    const val TYPE_VIDEO: Byte = 0x02

    const val MAX_CONTROL_PACKET_BYTES = 1 * 1024 * 1024 // 1 MB safety cap
    const val MAX_VIDEO_PACKET_BYTES = 8 * 1024 * 1024   // 8 MB safety cap

    data class RawPacket(val type: Byte, val payload: ByteArray) {
        override fun equals(other: Any?): Boolean {
            if (this === other) return true
            if (other !is RawPacket) return false
            return type == other.type && payload.contentEquals(other.payload)
        }

        override fun hashCode(): Int {
            return 31 * type + payload.contentHashCode()
        }
    }

    @Throws(IOException::class)
    fun writePacket(out: DataOutputStream, type: Byte, payload: ByteArray) {
        if (type != TYPE_CONTROL && type != TYPE_VIDEO) {
            throw IOException("Unsupported packet type: $type")
        }
        out.writeByte(type.toInt() and 0xFF)
        // DataOutputStream.writeInt is guaranteed Big-Endian per JVM spec
        out.writeInt(payload.size)
        out.write(payload)
        out.flush()
    }

    @Throws(IOException::class)
    fun readPacket(input: DataInputStream): RawPacket {
        val typeInt = input.read()
        if (typeInt < 0) {
            throw EOFException("Connection closed by Windows receiver")
        }
        val type = typeInt.toByte()
        // DataInputStream.readInt is guaranteed Big-Endian per JVM spec
        val length = input.readInt()
        val maxSize = if (type == TYPE_CONTROL) MAX_CONTROL_PACKET_BYTES else MAX_VIDEO_PACKET_BYTES
        if (length < 0 || length > maxSize) {
            throw IOException("Invalid packet length ($length) for type=$type")
        }
        val payload = ByteArray(length)
        input.readFully(payload)
        return RawPacket(type = type, payload = payload)
    }
}
