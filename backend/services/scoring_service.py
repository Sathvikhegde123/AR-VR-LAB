def calculate_score(answers):
    if not answers:
        return 0, 0

    total = sum(
        answer.get("score", answer.get("selected_score", 0))
        for answer in answers
    )

    max_score = len(answers) * 4

    percentage = round((total / max_score) * 100, 2) if max_score > 0 else 0

    return total, percentage