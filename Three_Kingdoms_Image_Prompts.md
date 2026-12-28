# 富甲三国 (Three Kingdoms Tycoon): image prompts

There are 78 pictures. Each prompt below is complete: paste it as it is into your image tool.

## How to use them

1. Make the six **lords** first, and use the one you like best as the style reference for everything else, if your tool allows that.
2. Save each picture under the exact file name shown, as `.png`, `.jpg` or `.webp`, in the folder `Art/ThreeKingdoms`.
3. Run this in the project folder. It shrinks every picture for the web and puts it in the site:

```powershell
python GameWeb/Resources/build_three_kingdoms_art.py
```

You can add pictures a few at a time. Any that are missing keep their simple drawn stand-in, and nothing breaks.

**Which to make first:** the 6 lords and the 22 cities make by far the biggest difference. After those come the 11 passes, works and corners, then the 29 card pictures.

**Check each picture for:** no writing in it (image tools often add false Chinese characters), a subject you can still recognise at thumbnail size, and a face that doesn't look like a known game, film or TV character. Also check that your tool's licence allows use on a public website.

## 1. The map (optional)

The game already has a drawn map in the old blue-green style, so you only need this if you want a richer one. Size: map.png, wide, 1600 × 1000 (8:5) or larger. The game draws the road, the shortcuts and the cities on top, so the picture must have **no roads and no cities**. Phones show the middle part of it, cropped upright.

### 富甲三国 map

File name: `map`

```text
Antique hand-painted map of ancient China in the blue-green landscape style of old Chinese scroll maps, wide 8:5 picture, seen from above with the mountains drawn standing up: small layered azurite and malachite mountains with fine ink creases, thick in the west and south-west and scattered in the south, open pale plains in the north-east; the golden Yellow River looping across the north, the blue Yangtze winding from west to east across the lower middle; the Great Wall with beacon towers along the top edge; the sea down the whole right-hand side, filled with fine rows of traditional scale-shaped waves; tiny pine trees. No boats and no clouds, because the game adds moving ones. No roads, no towns, no buildings other than the wall. Flat, low contrast, aged tea-coloured silk background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 2. Cover picture

Size: wide, 1920 × 1080 or larger. For the game's page and for sharing.

### Cover

File name: `cover`

```text
A wide view over ancient China at sunrise: a grand walled capital city with golden roofs on the right, a river with sailing war junks in the middle, misty mountains and a winding road with a small group of riders carrying plain blue, green and red banners on the left. Calm empty sky in the upper left for a title. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 3. Lords

Size: square, 1024 × 1024. Head and shoulders, face in the upper middle, because the site also cuts a small round token from each one. Generate all six in one session so they match.

### 曹操 Cao Cao

File name: `lord-caocao`

```text
Portrait of a shrewd middle-aged Chinese warlord and statesman, narrow thoughtful eyes, neat black beard, dark blue robe over bronze scale armour, black official's hat, slight knowing smile, pale blue background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 刘备 Liu Bei

File name: `lord-liubei`

```text
Portrait of a kind, dignified Chinese lord in his forties, gentle eyes, large earlobes, short beard, green robe with a simple gold hairpiece, warm calm expression, pale green background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 孙权 Sun Quan

File name: `lord-sunquan`

```text
Portrait of a confident young Chinese ruler, strong jaw, reddish-brown beard, bright eyes, red robe with gold collar and a small gold crown, river mist behind, pale red background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 袁绍 Yuan Shao

File name: `lord-yuanshao`

```text
Portrait of a proud Chinese nobleman general in his fifties, long handsome face, full moustache and beard, ornate golden armour with an ochre cloak, chin raised, pale gold background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 吕布 Lu Bu

File name: `lord-lubu`

```text
Portrait of a powerful young Chinese warrior, fierce brows, clean-shaven, dark red and black armour with a fur collar, two very long pheasant feathers rising from his headpiece, pale grey-purple background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 诸葛亮 Zhuge Liang

File name: `lord-zhugeliang`

```text
Portrait of a wise, serene Chinese strategist in his thirties, slim face, thin moustache and small beard, white robe with grey edges, a tall silk scholar's hat, holding a white crane-feather fan at his chest, pale jade background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

## 4. Cities

Size: square, 1024 × 1024. Each one is a place on the board, and is seen at about 60 pixels wide most of the time.

### 永昌 Yongchang

File name: `city-yongchang`

```text
A remote jungle frontier town of bamboo stilt houses, with a decorated elephant in front, tall tropical trees, green mountains. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 建宁 Jianning

File name: `city-jianning`

```text
A highland town beside a wide blue lake, with a large bronze drum in front and red earth hills behind. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 武威 Wuwei

File name: `city-wuwei`

```text
A desert garrison town on the Silk Road with mud-brick walls, two camels in front, and snow mountains on the horizon. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 天水 Tianshui

File name: `city-tianshui`

```text
A hilltop fort of rammed earth above a green river valley with terraced wheat fields and a few cavalry riders. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 陇西 Longxi

File name: `city-longxi`

```text
Strong horses grazing on rolling yellow-green grassland, with a small beacon tower on a hill. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 会稽 Kuaiji

File name: `city-kuaiji`

```text
A gentle water town with an arched stone bridge, a small covered boat, willow trees and low green hills. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 柴桑 Chaisang

File name: `city-chaisang`

```text
A naval camp on a great lake with several war junks with ribbed sails moored at wooden docks. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 建业 Jianye

File name: `city-jianye`

```text
A mighty stone river fortress with high walls right on the edge of the wide Yangtze, and one red-sailed ship passing. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 汉中 Hanzhong

File name: `city-hanzhong`

```text
A narrow wooden plank road fixed to a steep cliff, opening onto a fertile golden valley. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 江州 Jiangzhou

File name: `city-jiangzhou`

```text
A hillside town of stacked wooden houses climbing above the meeting of two rivers, in mist. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 成都 Chengdu

File name: `city-chengdu`

```text
A rich market street with long rolls of colourful brocade silk hanging to dry, and a tall pavilion behind. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 长沙 Changsha

File name: `city-changsha`

```text
A riverside city with an orange-tree island in the river and a graceful tower, in warm autumn light. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 江陵 Jiangling

File name: `city-jiangling`

```text
A strong square city wall with a big gate tower, a wide moat and full grain boats arriving. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 襄阳 Xiangyang

File name: `city-xiangyang`

```text
A fortress city with thick walls between a broad river and steep green hills, with a drawbridge. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 北平 Beiping

File name: `city-beiping`

```text
A northern frontier city with a long wall climbing snowy hills, and white horses at the gate. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 南皮 Nanpi

File name: `city-nanpi`

```text
A walled town on a flat plain of golden wheat, with a wooden grain store and ox carts. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 邺城 Ye

File name: `city-ye`

```text
Three very tall terrace towers joined by high flying bridges, rising above a city wall. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 下邳 Xiapi

File name: `city-xiapi`

```text
A walled city surrounded by flood water, its tall white gate tower reflected in it. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 宛城 Wancheng

File name: `city-wancheng`

```text
An army camp of tents and plain banners in front of a city gate at dusk, with a blacksmith's fire glowing. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 许昌 Xuchang

File name: `city-xuchang`

```text
A grand imperial palace hall with blue-grey roofs, a long stone staircase and lotus ponds. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 长安 Chang'an

File name: `city-changan`

```text
A huge ancient capital with a towering red double-roof gate and a broad avenue leading to it. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 洛阳 Luoyang

File name: `city-luoyang`

```text
The most splendid capital: golden-roofed imperial palace, blooming peonies in front, morning light. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 5. City stages

Size: square, 1024 × 1024. Shown large when a city is upgraded. Use the same viewpoint for all four, so the city seems to grow.

### 城墙 Walls

File name: `stage-1`

```text
A small ancient Chinese town newly enclosed by a sturdy grey stone city wall with one simple gate, seen from slightly above. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 兵营 Barracks

File name: `stage-2`

```text
The same small walled Chinese town, seen from slightly above, now with rows of army tents, weapon racks and plain banners inside the wall. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 太守府 Governor's hall

File name: `stage-3`

```text
The same walled Chinese town, seen from slightly above, now with a large governor's hall with a sweeping green-tiled roof and a courtyard in the centre. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 都城 Capital

File name: `stage-4`

```text
The same Chinese city, seen from slightly above, now a magnificent capital with a golden-roofed palace, tall gate towers and flying gold banners. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 6. Passes and works

Size: square, 1024 × 1024.

### 剑阁 Jiange Pass

File name: `pass-jiange`

```text
A narrow mountain pass between sword-shaped cliffs with a wooden gate tower wedged in the gap. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 赤壁渡 Red Cliffs port

File name: `pass-chibi`

```text
A ferry port beneath tall red cliffs beside a wide river, with a few boats. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 虎牢关 Hulao Pass

File name: `pass-hulao`

```text
A massive stone fortress gate blocking a mountain road, with heavy wooden doors and watch towers. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 潼关 Tong Pass

File name: `pass-tong`

```text
A fortress pass high on a yellow loess cliff above a bend of the Yellow River. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 盐池 Salt works

File name: `works-salt`

```text
White salt pans shining in the sun, with workers raking salt into neat white cones. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 铁官 Iron works

File name: `works-iron`

```text
An ancient Chinese iron foundry with a glowing clay furnace, bellows and an anvil. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 7. Corners and the levy

Size: square, 1024 × 1024.

### 朝堂 The Court

File name: `corner-court`

```text
An imperial throne hall with red columns, a golden throne on a raised platform and an open scroll on a low table, no people. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 天牢 The Dungeon

File name: `corner-dungeon`

```text
A dim stone prison corridor with thick wooden bars, one oil lamp and a shaft of light, no people. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 桃园 The Peach Garden

File name: `corner-garden`

```text
An orchard of pink peach trees in full bloom with a stone table and three wine cups, petals falling. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 华容道 Huarong Pass

File name: `corner-huarong`

```text
A muddy, misty forest path between dark trees, with the shadows of waiting soldiers. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 征兵 The levy

File name: `space-levy`

```text
A recruiting table with a bamboo scroll, a brush and strings of round copper coins with square holes, and a line of new soldiers' helmets and spears behind. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 8. 锦囊 stratagem cards

Size: square, 1024 × 1024.

### 锦囊 card back

File name: `card-back`

```text
A small embroidered silk pouch in jade green with a gold drawstring, centred on a plain dark green silk background, ornamental cloud pattern. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 空城计 Empty Fort

File name: `card-emptyfort`

```text
A calm scholar in white playing a zither alone on top of a city wall above a wide open gate, a puzzled army in the distance. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 草船借箭 Borrowing Arrows

File name: `card-borrowingarrows`

```text
Boats lined with straw bundles in thick river fog, bristling with hundreds of arrows. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 火烧赤壁 Fire at Red Cliffs

File name: `card-redcliffs`

```text
A fleet of war ships on fire at night, orange flames reflected in a dark river below red cliffs. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 借东风 Borrowing the East Wind

File name: `card-eastwind`

```text
A robed strategist on a wooden altar raising a feather fan, banners streaming in a strong wind. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 桃园结义 Oath of the Peach Garden

File name: `card-gardenoath`

```text
Three sworn brothers seen from behind, raising wine cups together under blossoming peach trees. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 苦肉计 Self-inflicted Wound

File name: `card-selfwound`

```text
An old general kneeling with head bowed before a commander's tent, a broken wooden rod on the ground. No blood, no wounds. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 连环计 Chained Ships

File name: `card-chainedships`

```text
A row of large war ships joined side by side with heavy iron chains on a calm river. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 调虎离山 Luring the Tiger

File name: `card-luringtiger`

```text
A great tiger walking down from its rocky mountain towards a flag planted in the valley. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 声东击西 Feint East, Strike West

File name: `card-feinteast`

```text
War drums and torches on the left side, while a silent line of riders slips away on the right side in moonlight. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 单骑救主 Lone Rider

File name: `card-lonerider`

```text
A single rider in white armour on a white horse galloping through dust, holding a bundled baby safely against his chest. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 过五关斩六将 Five Passes

File name: `card-fivepasses`

```text
A long-bearded general in a green robe riding a red horse along a road through a series of five fortress gates. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 三顾茅庐 Three Visits

File name: `card-threevisits`

```text
Three travellers waiting in the snow outside the bamboo gate of a small thatched cottage. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 舌战群儒 War of Words

File name: `card-warofwords`

```text
One scholar with a feather fan standing confidently in a hall, facing a half circle of seated arguing officials. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border. The face and costume must be an original design, not resembling any film, television or video game version of the character.
```

### 望梅止渴 Plums Ahead

File name: `card-plumsahead`

```text
Tired, thirsty soldiers on a dry road looking up hopefully at a far green hill of plum trees. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 9. 天时 event cards

Size: square, 1024 × 1024.

### 天时 card back

File name: `event-back`

```text
A golden sun and silver moon among swirling clouds, centred on a plain deep blue silk background. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 黄巾起义 Yellow Turban Rising

File name: `event-yellowturbans`

```text
A crowd of farmers wearing yellow headscarves, holding up farm tools and yellow banners on a hill. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 丰年 Bumper Harvest

File name: `event-bumperharvest`

```text
Heavy golden rice in the fields and farmers carrying full baskets, happy and sunny. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 天子赏赐 Imperial Gift

File name: `event-imperialgift`

```text
A palace messenger presenting an open lacquer chest full of gold and silk. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 屯田 Military Farms

File name: `event-militaryfarms`

```text
Soldiers ploughing a green field with an ox, their spears and helmets resting at the edge. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 寿宴 Birthday Banquet

File name: `event-birthdaybanquet`

```text
A festive table with longevity peaches, wine jars and red lanterns in a hall. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 招贤令 Call for Talent

File name: `event-callfortalent`

```text
People gathering in front of a notice board with a large blank scroll beside a city gate. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 进京面圣 Summoned to Court

File name: `event-summonedtocourt`

```text
A small figure in official robes climbing a long white staircase towards a golden palace. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 进军洛阳 March on Luoyang

File name: `event-marchonluoyang`

```text
A long army column with plain banners marching along a road towards a distant golden capital. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 失路华容 Lost at Huarong

File name: `event-lostathuarong`

```text
A weary rider leading an exhausted horse through deep mud in a foggy forest. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 瘟疫 Plague

File name: `event-plague`

```text
A healer carrying herbs through a quiet, misty empty street with closed doors, medicine steaming in a pot. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 水淹七军 Flood

File name: `event-flood`

```text
A huge wave of river water rushing over an abandoned army camp of tents and flags. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 地震 Earthquake

File name: `event-earthquake`

```text
A cracked city wall and a tilting watch tower with dust rising, a deep crack across the ground. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 离间计 Sowing Discord

File name: `event-sowingdiscord`

```text
Two noblemen turned back to back in suspicion, while a shadowy hand holds out a secret letter between them. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

## 10. 特色建筑 Special buildings

Size: square, 1024 × 1024. Shown small, next to each choice, so keep them simple.

### 市集 Market

File name: `building-market`

```text
A lively ancient Chinese street market with cloth-roofed stalls, baskets of grain and rolls of silk, one merchant weighing goods. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 酒楼 Tavern

File name: `building-tavern`

```text
A two-storey timber wine house at dusk with warm lamplight in the windows, wine jars stacked by the door and a plain cloth streamer on a pole. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 乐坊 Music house

File name: `building-musichouse`

```text
An open timber pavilion where a musician in flowing Han dynasty robes plays a guqin zither, with bronze bells hanging behind. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```

### 民居 Housing

File name: `building-housing`

```text
A cosy cluster of courtyard homes with grey tile roofs, cooking smoke rising, a mulberry tree and chickens in the yard. Traditional Chinese ink-and-colour painting (gongbi fine line with soft shui-mo ink washes) on warm cream rice paper, muted jade green, ochre and antique gold palette, soft daylight, late Han dynasty China around 200 AD. Ancient buildings only: rammed-earth and stone walls, timber halls, grey clay tile roofs, watch towers; nothing modern or later than 300 AD. One clear main subject with a strong silhouette, simple background, little fine detail so it still reads when very small. Original design. No text, no letters, no Chinese characters, no seals, no signature, no watermark, no border.
```
