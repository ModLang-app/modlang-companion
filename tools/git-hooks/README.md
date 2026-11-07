# git hooks

`.git/hooks` 는 git 이 추적하지 않는다. 클론 뒤 한 번 설치:

    cp tools/git-hooks/pre-commit .git/hooks/pre-commit && chmod +x .git/hooks/pre-commit

내용은 gitleaks(스테이징분) + 스테이징 트리 검사(python: compileall + ruff F,E9 / companion: XML 형식).
