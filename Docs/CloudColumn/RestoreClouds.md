# 구름 형태 개편 전 버전으로 복원하기

기준은 로컬 Git 태그 `cloud-before-cumulus-20261218`이며 커밋은 `8a9d7e2c2dbda19d1b8be0051a3367bb2a317725`이다. 기존 소스와 프로필은 이미 해당 커밋에 있어 별도 씬, 텍스처, 프로젝트 사본, 빌드 백업을 추가하지 않았다. 이 태그는 이번 작업 전까지 적용한 원거리 구름 소실, 노이즈, 조명 흔들림 수정도 포함한다.

아래 절차는 PowerShell에서 프로젝트 루트를 기준으로 한다. 작업을 옮길 때는 이 커밋이 포함된 Git 이력도 함께 보관한다. 태그가 없는 저장소에서도 전체 커밋 해시가 유효하면 복원할 수 있다. 실행 파일이나 프로젝트 파일만 복사한 폴더에서는 사용할 수 없다.

## 복원 전 확인

Unity에서 편집 중인 씬을 직접 저장하고 플레이 모드를 종료한 뒤 에디터를 닫는다. 복원 대상 파일에 작업 중인 변경이 있으면 먼저 해당 변경만 별도 커밋에 보관한다. 아래 명령은 씬, 섬, 나무, 팔레트와 다른 작업 파일을 건드리지 않는다.

```powershell
Set-Location -LiteralPath 'D:\Dev\ClouDream'
$before = '8a9d7e2c2dbda19d1b8be0051a3367bb2a317725'
$paths = @(
    'Assets/ClouDream/LayeredClouds/Resources/CloudColumn.compute'
    'Assets/ClouDream/LayeredClouds/Data/Cloud Column.asset'
    'Assets/ClouDream/LayeredClouds/Data/Voyage Geography.asset'
    'Assets/ClouDream/LayeredClouds/Runtime/CloudColumnProfile.cs'
    'Assets/ClouDream/LayeredClouds/Runtime/CloudColumnRenderer.cs'
    'Assets/ClouDream/LayeredClouds/Runtime/CloudGeographyProfile.cs'
    'Assets/ClouDream/LayeredClouds/Runtime/CloudFlightPath.cs'
    'Tools/CloudColumn/Coverage.cs'
    'Tools/CloudColumn/Flight.cs'
    'Docs/CloudColumn/README.md'
    'Docs/CloudColumn/Voyage.md'
    'Assets/ClouDream/LayeredClouds/Resources/CloudColumnView.shader'
)
git show --no-patch --oneline $before
git status --short -- $paths
git diff --stat $before HEAD -- $paths
```

## 이전 구름으로 전환

위에서 정의한 변수를 그대로 사용한다. 이후 같은 파일에 추가한 기능도 이 작업 사본에서는 이전 상태로 돌아가므로 먼저 차이를 확인한다. `HEAD`와 커밋 이력은 유지된다.

```powershell
$changes = git status --porcelain -- $paths
if ($LASTEXITCODE -ne 0 -or $changes) { throw '대상 파일의 변경 내용을 먼저 보관하세요.' }
foreach ($path in $paths) {
    git cat-file -e "${before}:$path"
    if ($LASTEXITCODE -ne 0) { throw "복원할 파일을 찾지 못했습니다. $path" }
}
git restore --source=$before --worktree -- $paths
if ($LASTEXITCODE -ne 0) { throw '복원 결과를 확인하세요.' }
git diff --exit-code $before -- $paths
```

마지막 명령이 아무 차이도 출력하지 않으면 파일이 일치한다. Unity를 다시 열고 셰이더 컴파일이 끝나면 `ClouDreamSky`에서 플레이한다. `Cloud Column`의 `Limits Km`이 −4와 124로 표시되는지, `L`로 출발 전망대에 복귀한 뒤 `N`을 세 번 눌러 북쪽 전망대로 이동했을 때 왕관 마을 양쪽에 원래의 높은 기둥이 보이는지 확인한다. 기존 실행 파일은 바뀌지 않으므로 배포용 실행 파일에는 별도 빌드가 필요하다.

## 전환을 취소하고 개편본으로 돌아오기

복원한 뒤 다른 작업이나 커밋을 하지 않은 상태에서만 아래 명령을 사용한다. 복원 후 수정한 내용이 있다면 먼저 따로 보관한다.

```powershell
git diff --quiet $before -- $paths
if ($LASTEXITCODE -ne 0) { throw '복원 후 변경된 파일을 확인하세요.' }
git restore --source=HEAD --worktree -- $paths
git status --short -- $paths
```

전체 프로젝트를 초기화하거나 브랜치를 전환할 필요가 없다. 과거의 구름 설정을 계속 사용할 경우에는 이전 상태로 전환한 뒤 변경 파일을 검토하고 해당 경로만 커밋하면 된다.
