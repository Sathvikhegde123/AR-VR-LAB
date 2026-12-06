import os
import threading

from dotenv import load_dotenv

load_dotenv()


_model = None
_model_lock = threading.Lock()


def _get_model():
    global _model

    if _model is None:
        with _model_lock:
            if _model is None:
                from faster_whisper import WhisperModel

                model_name = os.getenv("WHISPER_MODEL", "base").strip() or "base"
                _model = WhisperModel(
                    model_name,
                    device="cpu",
                    compute_type="int8",
                )
    return _model


def transcribe_audio(audio_path):
    segments, _ = _get_model().transcribe(audio_path)
    transcript = " ".join(
        segment.text.strip()
        for segment in segments
        if segment.text and segment.text.strip()
    ).strip()
    if not transcript:
        raise ValueError("No speech could be recognized in the uploaded audio")
    return transcript
