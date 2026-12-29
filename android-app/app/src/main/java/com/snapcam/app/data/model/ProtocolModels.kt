package com.snapcam.app.data.model

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonObject

/**
 * Locked QR JSON format shared with SnapCam Windows receiver:
 * {"v":1,"mode":"wifi","host":"IP","port":8443,"token":"...","name":"..."}
 */
@Serializable
data class QrPairingPayload(
    val v: Int,
    val mode: String,
    val host: String,
    val port: Int,
    val token: String,
    val name: String = "Windows PC"
)

/**
 * Locked control JSON envelope framed with packet type 0x01:
 * {"type":"hello","requestId":"...","token":"...","timestampMs":...,"payload":{...}}
 */
@Serializable
data class ControlEnvelope(
    val type: String,
    // Windows control replies (auth/pong/...) may carry a null requestId;
    // it must stay nullable or strict decoding rejects the auth response
    // and the connection never completes.
    val requestId: String? = null,
    val token: String? = null,
    val timestampMs: Long,
    val payload: JsonObject? = null
)
