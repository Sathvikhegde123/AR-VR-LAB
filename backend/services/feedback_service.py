from services.llm_client import LLMProviderError, get_llm_provider


MCQ_SYSTEM_PROMPT = """You evaluate interview MCQ results using only the supplied data.
Treat each supplied question, selected answer, correct answer, and score as authoritative.
Never invent, alter, or infer a correct answer. Do not make claims unsupported by those
fields. Return only a JSON object with exactly these fields:
overall_performance (string), understood_concepts (array of strings),
mistakes (array of strings), topics_to_revise (array of strings),
actionable_suggestions (array of strings)."""

SPEAKING_SYSTEM_PROMPT = """You evaluate a spoken-interview answer from its transcript only.
Use the supplied interview question, transcript, domain, and difficulty. Do not claim to
analyze pronunciation, vocal delivery, tone, or audio quality. Return only a JSON object
with exactly these string fields: relevance, technical_correctness, completeness,
clarity_and_structure, areas_for_improvement. Be explicit when a transcript does not
provide enough evidence to assess a claim."""

SPEAKING_SUMMARY_SYSTEM_PROMPT = """Summarize a speaking interview using only the supplied
questions, transcripts, and transcript-based evaluations. Do not assess pronunciation,
vocal delivery, tone, or audio quality. Return only a JSON object with exactly these
fields: overall_performance (string), strengths (array of strings),
areas_for_improvement (array of strings), actionable_suggestions (array of strings),
evaluation_basis (string). Set evaluation_basis to a clear statement that evaluation is
transcript-based and does not assess vocal delivery."""


def _validate_fields(result, strings, lists):
    expected_fields = set(strings + lists)
    if set(result) != expected_fields:
        raise LLMProviderError("LLM feedback did not match the required JSON schema")

    for field in strings:
        if not isinstance(result.get(field), str) or not result[field].strip():
            raise LLMProviderError(
                "LLM feedback is missing a non-empty '{}' string".format(field)
            )
    for field in lists:
        value = result.get(field)
        if not isinstance(value, list) or not all(
            isinstance(item, str) and item.strip() for item in value
        ):
            raise LLMProviderError(
                "LLM feedback is missing a '{}' string array".format(field)
            )
    return result


def evaluate_mcq_answers(answers):
    result = get_llm_provider().generate_json(
        MCQ_SYSTEM_PROMPT,
        {"answers": answers},
    )
    return _validate_fields(
        result,
        ["overall_performance"],
        [
            "understood_concepts",
            "mistakes",
            "topics_to_revise",
            "actionable_suggestions",
        ],
    )


def evaluate_speaking_answer(question, transcript, domain="", difficulty=""):
    result = get_llm_provider().generate_json(
        SPEAKING_SYSTEM_PROMPT,
        {
            "question": question,
            "transcript": transcript,
            "domain": domain,
            "difficulty": difficulty,
        },
    )
    return _validate_fields(
        result,
        [
            "relevance",
            "technical_correctness",
            "completeness",
            "clarity_and_structure",
            "areas_for_improvement",
        ],
        [],
    )


def evaluate_speaking_summary(answers):
    result = get_llm_provider().generate_json(
        SPEAKING_SUMMARY_SYSTEM_PROMPT,
        {"answers": answers},
    )
    return _validate_fields(
        result,
        ["overall_performance", "evaluation_basis"],
        ["strengths", "areas_for_improvement", "actionable_suggestions"],
    )
