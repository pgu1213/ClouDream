# labelled sheets of the style study -> Docs/CloudArtStyle (powershell -File sheets.ps1)
Add-Type -AssemblyName System.Drawing
$b = Join-Path $PSScriptRoot '_build'; $d = Join-Path $PSScriptRoot '..\..\Docs\CloudArtStyle'
function Write-Sheet($name, $cols, $cw, $ch, $items, $title) {
  $rows = [math]::Ceiling($items.Count / $cols); $lh = 34; $g0 = 8; $top = 58
  $W = $cols * ($cw + $g0) + $g0; $H = $top + $rows * ($ch + $lh + $g0)
  $bmp = New-Object System.Drawing.Bitmap $W, $H; $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.Clear([System.Drawing.Color]::FromArgb(28, 30, 34)); $g.InterpolationMode = 'HighQualityBicubic'; $g.TextRenderingHint = 'AntiAlias'
  $f = New-Object System.Drawing.Font 'Malgun Gothic', 15; $ft = New-Object System.Drawing.Font 'Malgun Gothic', 21, ([System.Drawing.FontStyle]::Bold)
  $br = [System.Drawing.Brushes]::White; $br2 = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(200, 206, 214))
  $g.DrawString($title, $ft, $br, 10, 9)
  for ($i = 0; $i -lt $items.Count; $i++) {
    $x = $g0 + ($i % $cols) * ($cw + $g0); $y = $top + [math]::Floor($i / $cols) * ($ch + $lh + $g0)
    $g.DrawString($items[$i][1], $f, $br2, $x, $y + 3)
    $p = Join-Path $b $items[$i][0]
    $im = [System.Drawing.Image]::FromFile($p); $s = [math]::Max($cw / $im.Width, $ch / $im.Height); $sw = $cw / $s; $sh = $ch / $s
    $g.DrawImage($im, (New-Object System.Drawing.Rectangle $x, ($y + $lh), $cw, $ch), (New-Object System.Drawing.Rectangle ([int](($im.Width - $sw) / 2)), ([int](($im.Height - $sh) / 2)), ([int]$sw), ([int]$sh)), ([System.Drawing.GraphicsUnit]::Pixel)); $im.Dispose()
  }
  $enc = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
  $ep = New-Object System.Drawing.Imaging.EncoderParameters 1; $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), ([long]93)
  $bmp.Save((Join-Path $d $name), $enc, $ep); $g.Dispose(); $bmp.Dispose(); Write-Output $name
}
$n = @{A6 = 'A6 맑은 여름'; D1 = 'D1 골든아워'; D2 = 'D2 봄꽃'; D3 = 'D3 초가을'; D4 = 'D4 푸른 밤'; D5 = 'D5 비 온 뒤' }; $t = 'A6', 'D1', 'D2', 'D3', 'D4', 'D5'
Write-Sheet '1_trees_and_clouds.jpg' 2 1280 720 @($t | ForEach-Object { , @("hill_$_.png", $n[$_]) }) '실제 나무 + 새 구름 스타일 (나무는 완성 모델 그대로, 구름만 시안)'
$i = @(); foreach ($k in 'A6', 'D1', 'D4') { $o = @{A6 = 'Day'; D1 = 'Sunset'; D4 = 'Night' }[$k]; $i += , @("cmp_before_$k.png", "지금의 구름 ($o) + 나무 $($n[$k])"); $i += , @("hill_$k.png", "새 구름 + 나무 $($n[$k])") }
Write-Sheet '2_before_after.jpg' 2 1280 720 $i '같은 나무 뒤에 놓은 지금의 구름과 새 구름'
$i = @(); foreach ($k in 'A6', 'D1', 'D4') { $i += , @("cmp_before_v_$k.png", "지금 · 명도 ($($n[$k]))"); $i += , @("cmp_after_v_$k.png", "새 구름 · 명도 ($($n[$k]))") }
Write-Sheet '3_value.jpg' 2 960 540 $i '명도만 본 비교: 나무는 어두운 쪽, 구름은 밝은 쪽을 맡는다'
$i = @(); foreach ($k in $t) { $i += , @("view_flight_$k.png", "비행 시점 · $($n[$k])") }; foreach ($k in 'A6', 'D1', 'D4') { $i += , @("view_high_$k.png", "높은 시점 · $($n[$k])") }; foreach ($k in 'A6', 'D1', 'D4') { $i += , @("back_$k.png", "역광 · $($n[$k])") }
Write-Sheet '4_flight_views.jpg' 3 960 540 $i '게임 시점의 구름바다 · 탑 · 뜬구름'
$i = @(); foreach ($k in $t) { $i += , @("view_tower_$k.png", "탑 · $($n[$k])") }; foreach ($k in $t) { $i += , @("view_raft_$k.png", "뜬구름 · $($n[$k])") }
Write-Sheet '5_forms.jpg' 3 800 600 $i '덩어리 시안 (같은 모양, 테마만 바꿈)'
Write-Sheet '6_three_tones.jpg' 4 600 600 @(@('cmp_tree.png', '나무 A6 (실제 렌더)'), @('cmp_tree_3.png', '나무를 세 톤으로 줄인 것'), @('cmp_cloud.png', '구름 A6 시안'), @('cmp_cloud_3.png', '구름을 세 톤으로 줄인 것'), @('cmp_tree2.png', '나무 D1 (실제 렌더)'), @('cmp_tree2_3.png', '나무를 세 톤으로 줄인 것'), @('cmp_cloud2.png', '구름 D1 시안'), @('cmp_cloud2_3.png', '구름을 세 톤으로 줄인 것')) '나무와 구름이 같은 세 톤으로 나뉘는지'
# palette card
$j = Get-Content (Join-Path $d 'cloud_style.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$tp = 'D:\Dev\PP_Web\blender\ghibli_tree\09_palette\palettes.json'; $tj = if (Test-Path $tp) { Get-Content $tp -Raw -Encoding UTF8 | ConvertFrom-Json } else { $null }
$W = 1900; $rh = 300; $H = 70 + 6 * $rh; $bmp = New-Object System.Drawing.Bitmap $W, $H; $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::FromArgb(28, 30, 34)); $g.TextRenderingHint = 'AntiAlias'
$f = New-Object System.Drawing.Font 'Malgun Gothic', 13; $fs = New-Object System.Drawing.Font 'Consolas', 11; $ft = New-Object System.Drawing.Font 'Malgun Gothic', 20, ([System.Drawing.FontStyle]::Bold)
$g.DrawString('테마별 색: 나무 잎 · 자작나무 껍질(흰 물체의 빛과 그늘) · 구름 · 하늘', $ft, [System.Drawing.Brushes]::White, 12, 14)
function Draw-Row($x, $y, $cols, $w, $h) { for ($q = 0; $q -lt $cols.Count; $q++) { $c = [System.Drawing.ColorTranslator]::FromHtml($cols[$q]); $g.FillRectangle((New-Object System.Drawing.SolidBrush $c), $x + $q * $w, $y, $w - 2, $h); $tb = if ($c.GetBrightness() -gt .55) { [System.Drawing.Brushes]::Black } else { [System.Drawing.Brushes]::White }; $g.DrawString($cols[$q].ToLower(), $fs, $tb, $x + $q * $w + 5, $y + $h - 24) } }
$y = 70; foreach ($k in $t) { $v = $j.themes.$k; $g.DrawString("$k  $($v.name)   해 방위 $($v.sun_az_el[0])°, 고도 $($v.sun_az_el[1])°", $f, [System.Drawing.Brushes]::White, 12, $y)
  if ($tj) { $g.DrawString('나무 잎', $f, [System.Drawing.Brushes]::LightGray, 12, $y + 40); Draw-Row 160 ($y + 30) $tj.$k.leaf.O[0] 130 46 }
  $g.DrawString('자작나무 껍질', $f, [System.Drawing.Brushes]::LightGray, 12, $y + 90); Draw-Row 160 ($y + 80) $v.bark 130 46
  $g.DrawString('하늘 위·중간·지평', $f, [System.Drawing.Brushes]::LightGray, 760, $y + 90); Draw-Row 940 ($y + 80) @($v.sky_top, $v.sky_mid, $v.sky_low) 130 46
  $g.DrawString('구름 10단', $f, [System.Drawing.Brushes]::LightGray, 12, $y + 160); Draw-Row 160 ($y + 130) $v.cloud 130 92
  $g.DrawString('|← 그늘 (깊은 골 → 열린 그늘) →|', $f, [System.Drawing.Brushes]::LightGray, 160, $y + 226); $g.DrawString('|← 경계 · 빛 (낮음 → 높음) →|', $f, [System.Drawing.Brushes]::LightGray, 810, $y + 226); $y += $rh }
$bmp.Save((Join-Path $d '7_palette.png')); Write-Output '7_palette.png'
