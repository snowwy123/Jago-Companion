# SPDX-License-Identifier: MIT
# Reads the words in a picture with the recogniser built into Windows. Nothing leaves the computer.
# Small lettering is enlarged and read again, and a picture on its side is turned until it reads best.
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.Runtime.WindowsRuntime,System.Drawing
$null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$null=[Windows.Storage.Streams.IRandomAccessStream,Windows.Storage.Streams,ContentType=WindowsRuntime]
$null=[Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null=[Windows.Graphics.Imaging.SoftwareBitmap,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null=[Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr,ContentType=WindowsRuntime]
$asTask=([System.WindowsRuntimeSystemExtensions].GetMethods()|Where-Object {$_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0]
function Await($operation,$type){$task=$asTask.MakeGenericMethod($type).Invoke($null,@($operation));$task.GetAwaiter().GetResult()}
$engine=[Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
if($null -eq $engine){throw 'No Windows OCR language is installed. Add text recognition for your language in Windows Language settings.'}
$limit=[Math]::Min(4000,[int][Windows.Media.Ocr.OcrEngine]::MaxImageDimension)
$source=New-Object System.Drawing.Bitmap $env:JAGO_OCR_INPUT
$width=$source.Width;$height=$source.Height
function Read-Picture([double]$scale,[int]$turn){
 $scale=[Math]::Min($scale,$limit/[Math]::Max($width,$height));$w=[Math]::Max(1,[int]($width*$scale));$h=[Math]::Max(1,[int]($height*$scale))
 # A narrow border keeps words that touch the edge readable, and tiny crops acceptable to the recogniser.
 $edge=24;$sheet=New-Object System.Drawing.Bitmap ($w+$edge*2),($h+$edge*2)
 $g=[System.Drawing.Graphics]::FromImage($sheet)
 try{$g.Clear($source.GetPixel(0,0));$g.InterpolationMode='HighQualityBicubic';$g.PixelOffsetMode='Half';$g.DrawImage($source,$edge,$edge,$w,$h)}finally{$g.Dispose()}
 if($turn){$sheet.RotateFlip([System.Drawing.RotateFlipType]([int]($turn/90)))}
 $path=$env:JAGO_OCR_INPUT+'.'+$turn+'.read.png';$sheet.Save($path,[System.Drawing.Imaging.ImageFormat]::Png);$sw=$sheet.Width;$sh=$sheet.Height;$sheet.Dispose()
 try{
  $file=Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($path)) ([Windows.Storage.StorageFile])
  $stream=Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
  try{
   $decoder=Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
   $bitmap=Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
   try{$result=Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])}finally{$bitmap.Dispose()}
  }finally{$stream.Dispose()}
 }finally{Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue}
 # Real words score; stray marks, and capitals inside a word as upside-down text gives, count against a reading.
 $score=0.0;$sizes=@();foreach($row in $result.Lines){foreach($word in $row.Words){$t=$word.Text;$sizes+=$word.BoundingRect.Height
  if($t -match "^[\p{Ps}\p{Pi}'`"]*(\p{L}[\p{L}'\u2019-]{2,}|\d+[\d.,:/%-]*)[\p{P}]*$"){$score+=$(if($t -cmatch '\p{Ll}\p{Lu}' -or ($t -match '\p{L}' -and $t -match '\d')){-$t.Length}else{$t.Length})}elseif($t.Length -le 2 -and $t -match '^[\p{L}\d][\p{P}]?$|^\p{L}{2}$'){$score+=.4}else{$score-=.5*$t.Length}}}
 $sizes=@($sizes|Sort-Object);$tall=if($sizes.Count){$sizes[[int][Math]::Floor($sizes.Count/2)]/$scale}else{0}
 @{result=$result;score=$score;scale=$scale;turn=$turn;w=$sw;h=$sh;edge=$edge;tall=$tall}
}
try{
 $best=Read-Picture 1 0
 # Lettering under about 20 pixels tall reads far better enlarged.
 if($best.tall -lt 20 -or $best.score -lt 12){$again=Read-Picture $(if($best.tall -gt 0 -and $best.tall -lt 14){3}else{2}) 0;if($again.score -ge $best.score){$best=$again}}
 $letters=($best.result.Text -replace '\s','').Length
 if($best.score -lt 12 -or $best.score -lt $letters*.7){$other=$null;foreach($turn in 90,270,180){$again=Read-Picture $best.scale $turn;if($null -eq $other -or $again.score -gt $other.score){$other=$again}};if($other.score -gt $best.score*1.3+6){$best=$other}}
 $words=New-Object System.Collections.ArrayList;$rows=New-Object System.Collections.ArrayList;$line=0
 $angle=if($null -eq $best.result.TextAngle){0}else{[double]$best.result.TextAngle};$rad=$angle*[Math]::PI/180;$back=(360-$best.turn)%360
 foreach($row in $best.result.Lines){
  $first=0;$left=1e9;$top=1e9;$right=-1e9;$bottom=-1e9
  foreach($word in $row.Words){$b=$word.BoundingRect;if(!$first){$first=$b.Width};$left=[Math]::Min($left,$b.X);$top=[Math]::Min($top,$b.Y);$right=[Math]::Max($right,$b.X+$b.Width);$bottom=[Math]::Max($bottom,$b.Y+$b.Height)
   # Tilted text is measured level, so its boxes are turned back about the middle of the picture.
   $cx=$b.X+$b.Width/2-$best.w/2;$cy=$b.Y+$b.Height/2-$best.h/2;$x=$cx*[Math]::Cos($rad)-$cy*[Math]::Sin($rad);$y=$cx*[Math]::Sin($rad)+$cy*[Math]::Cos($rad)
   if($best.turn -eq 90){$k=$x;$x=$y;$y=-$k}elseif($best.turn -eq 180){$x=-$x;$y=-$y}elseif($best.turn -eq 270){$k=$x;$x=-$y;$y=$k}
   $w=$b.Width/$best.scale;$h=$b.Height/$best.scale;$px=$x/$best.scale+$width/2;$py=$y/$best.scale+$height/2
   $null=$words.Add(@{text=$word.Text;x=[Math]::Round($px-$w/2,2);y=[Math]::Round($py-$h/2,2);w=[Math]::Round($w,2);h=[Math]::Round($h,2);a=[Math]::Round($angle+$back,2);line=$line})}
  $null=$rows.Add(@{text=$row.Text;left=$left;top=$top;right=$right;bottom=$bottom;tall=$bottom-$top;first=$first});$line++
 }
 # The same words with lines joined into paragraphs, for pasting into something else.
 $flow='';for($i=0;$i -lt $rows.Count;$i++){$r=$rows[$i];if($i){$p=$rows[$i-1];$tall=[Math]::Max($p.tall,$r.tall)
   $wide=($rows|Where-Object {[Math]::Abs($_.left-$p.left) -lt $tall*2}|ForEach-Object {$_.right}|Measure-Object -Maximum).Maximum
   $apart=$r.top -lt $p.top -or $r.top-$p.bottom -gt $tall*.95 -or [Math]::Abs($r.left-$p.left) -gt $tall*2.5 -or [Math]::Min($p.tall,$r.tall) -lt $tall*.55
   # A line that stopped although the next word would have fitted was ended on purpose.
   $short=$wide-$p.right -gt $r.first+$tall*.7;$list=$r.text -match '^\s*([-*\u2022\u00b7]|\d{1,2}[.)])\s'
   if($r.top -lt $p.top -and !$short -and $p.text -match '[\p{L},]$'){$flow+=' '}elseif($apart -or $short -or $list){$flow+=[Environment]::NewLine}elseif($p.text -match '\p{L}-$' -and $r.text -cmatch '^\p{Ll}'){$flow=$flow.Substring(0,$flow.Length-1)}else{$flow+=' '}}
  $flow+=$r.text}
 @{ok=$true;text=(@($best.result.Lines|ForEach-Object {$_.Text}) -join [Environment]::NewLine);flow=$flow;words=@($words);language=$engine.RecognizerLanguage.DisplayName;width=$width;height=$height}|ConvertTo-Json -Compress -Depth 6
}finally{$source.Dispose()}
