import json
import os
from abc import ABC, abstractmethod
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen

from dotenv import load_dotenv

load_dotenv()


class LLMError(RuntimeError):
    pass


class LLMConfigurationError(LLMError):
    pass


class LLMProviderError(LLMError):
    pass


def _message_text(content):
    if isinstance(content, str):
        return content
    if isinstance(content, list):
        text_parts = [
            part["text"]
            for part in content
            if isinstance(part, dict) and isinstance(part.get("text"), str)
        ]
        if text_parts:
            return "\n".join(text_parts)
    raise LLMProviderError("LLM provider response was missing text content")


def _parse_json_object(content):
    try:
        result = json.loads(content)
    except json.JSONDecodeError:
        decoder = json.JSONDecoder()
        result = None
        for index, character in enumerate(content):
            if character != "{":
                continue
            try:
                candidate, _ = decoder.raw_decode(content, index)
            except json.JSONDecodeError:
                continue
            if isinstance(candidate, dict):
                result = candidate
                break
        if result is None:
            raise LLMProviderError(
                "LLM provider did not return valid JSON feedback"
            )

    if not isinstance(result, dict):
        raise LLMProviderError("LLM feedback must be a JSON object")
    return result


class LLMProvider(ABC):
    @abstractmethod
    def generate_json(self, system_prompt, payload):
        raise NotImplementedError


class OpenAICompatibleLLMProvider(LLMProvider):
    """Provider adapter for services exposing an OpenAI-compatible chat endpoint."""

    def __init__(self):
        self.base_url = os.getenv("LLM_API_BASE_URL", "").strip().rstrip("/")
        self.model = os.getenv("LLM_MODEL", "").strip()
        self.api_key = os.getenv("LLM_API_KEY", "").strip()

        missing = [
            name
            for name, value in (
                ("LLM_API_BASE_URL", self.base_url),
                ("LLM_MODEL", self.model),
                ("LLM_API_KEY", self.api_key),
            )
            if not value
        ]
        if missing:
            raise LLMConfigurationError(
                "Configure the following backend environment variables: "
                + ", ".join(missing)
            )

    def generate_json(self, system_prompt, payload):
        endpoint = self.base_url
        if not endpoint.endswith("/chat/completions"):
            endpoint += "/chat/completions"

        body = json.dumps({
            "model": self.model,
            "temperature": 0.2,
            "response_format": {"type": "json_object"},
            "messages": [
                {"role": "system", "content": system_prompt},
                {"role": "user", "content": json.dumps(payload, ensure_ascii=False)},
            ],
        }).encode("utf-8")
        request = Request(
            endpoint,
            data=body,
            headers={
                "Authorization": "Bearer " + self.api_key,
                "Content-Type": "application/json",
            },
            method="POST",
        )

        
        try:
            print("\n========== LLM REQUEST ==========")
            print("Endpoint:", endpoint)
            print("Model:", self.model)

            with urlopen(request, timeout=60) as response:
                response_data = json.loads(response.read().decode("utf-8"))

            print("LLM HTTP Status: 200")
            print("=================================\n")

        except HTTPError as error:
            error_body = error.read().decode("utf-8", errors="replace")

            print("\n========== LLM HTTP ERROR ==========")
            print("HTTP Status:", error.code)
            print("Reason:", error.reason)
            print("Endpoint:", endpoint)
            print("Model:", self.model)
            print("Error Details:", error_body)
            print("====================================\n")

            raise LLMProviderError(
                "LLM provider returned HTTP {}: {}".format(
                    error.code, error_body
                )
            ) from error

        except URLError as error:
            print("\n========== LLM CONNECTION ERROR ==========")
            print("Reason:", error.reason)
            print("Endpoint:", endpoint)
            print("===========================================\n")

            raise LLMProviderError(
                "Could not connect to the configured LLM provider: {}".format(
                    error.reason
                )
            ) from error

        except (TimeoutError, OSError) as error:
            print("\n========== LLM REQUEST FAILED ==========")
            print("Error:", repr(error))
            print("========================================\n")

            raise LLMProviderError(
                "The configured LLM provider request failed: {}".format(error)
            ) from error

        except (UnicodeDecodeError, json.JSONDecodeError) as error:
            print("\n========== LLM RESPONSE ERROR ==========")
            print("Error:", repr(error))
            print("========================================\n")

            raise LLMProviderError(
                "LLM provider returned an invalid response: {}".format(error)
            ) from error

        try:
            content = response_data["choices"][0]["message"]["content"]
        except (KeyError, IndexError, TypeError) as error:
            raise LLMProviderError(
                "LLM provider response did not contain a chat completion"
            ) from error

        return _parse_json_object(_message_text(content))


def get_llm_provider():
    return OpenAICompatibleLLMProvider()
