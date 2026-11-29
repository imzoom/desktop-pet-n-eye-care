const fs = require('fs');
const path = require('path');
const zlib = require('zlib');
const { applySwordPowerFx } = require('./sword-power-fx');

// CRC32 table for PNG generation
const crcTable = new Uint32Array(256);
for (let n = 0; n < 256; n++) {
  let c = n;
  for (let k = 0; k < 8; k++) {
    c = (c & 1) ? (0xedb88320 ^ (c >>> 1)) : (c >>> 1);
  }
  crcTable[n] = c;
}

function crc32(buf) {
  let crc = 0xffffffff;
  for (let i = 0; i < buf.length; i++) {
    crc = crcTable[(crc ^ buf[i]) & 0xff] ^ (crc >>> 8);
  }
  return (crc ^ 0xffffffff) >>> 0;
}

function createChunk(type, data) {
  const len = data.length;
  const chunk = Buffer.alloc(12 + len);
  chunk.writeUInt32BE(len, 0);
  chunk.write(type, 4, 4, 'ascii');
  data.copy(chunk, 8);
  const typeAndData = chunk.subarray(4, 8 + len);
  chunk.writeUInt32BE(crc32(typeAndData), 8 + len);
  return chunk;
}

function decodePNG(filePath) {
  const buf = fs.readFileSync(filePath);
  let pos = 8, width, height, bitDepth, colorType;
  const idatChunks = [];
  while (pos < buf.length) {
    const len = buf.readUInt32BE(pos);
    const type = buf.toString('ascii', pos + 4, pos + 8);
    if (type === 'IHDR') {
      width = buf.readUInt32BE(pos + 8);
      height = buf.readUInt32BE(pos + 12);
      bitDepth = buf.readUInt8(pos + 16);
      colorType = buf.readUInt8(pos + 17);
    } else if (type === 'IDAT') {
      idatChunks.push(buf.subarray(pos + 8, pos + 8 + len));
    }
    pos += 12 + len;
  }
  const decompressed = zlib.inflateSync(Buffer.concat(idatChunks));
  const bytesPerPixel = 4;
  const scanlineLength = width * bytesPerPixel;
  const pixels = Buffer.alloc(width * height * 4);
  let srcPos = 0, dstPos = 0;
  function paeth(a, b, c) {
    const p = a + b - c;
    const pa = Math.abs(p - a), pb = Math.abs(p - b), pc = Math.abs(p - c);
    return (pa <= pb && pa <= pc) ? a : (pb <= pc) ? b : c;
  }
  for (let y = 0; y < height; y++) {
    const filterType = decompressed[srcPos++];
    const lineStart = dstPos;
    const prevLineStart = (y === 0) ? -1 : (y - 1) * scanlineLength;
    for (let x = 0; x < scanlineLength; x++) {
      const raw = decompressed[srcPos++];
      const a = (x >= bytesPerPixel) ? pixels[lineStart + x - bytesPerPixel] : 0;
      const b = (prevLineStart >= 0) ? pixels[prevLineStart + x] : 0;
      const c = (x >= bytesPerPixel && prevLineStart >= 0) ? pixels[prevLineStart + x - bytesPerPixel] : 0;
      let val = 0;
      switch (filterType) {
        case 0: val = raw; break;
        case 1: val = (raw + a) & 0xff; break;
        case 2: val = (raw + b) & 0xff; break;
        case 3: val = (raw + Math.floor((a + b) / 2)) & 0xff; break;
        case 4: val = (raw + paeth(a, b, c)) & 0xff; break;
      }
      pixels[dstPos++] = val;
    }
  }
  return { width, height, pixels };
}

function encodePNG(width, height, rgbaBuffer) {
  const header = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8;
  ihdr[9] = 6; // RGBA
  ihdr[10] = 0;
  ihdr[11] = 0;
  ihdr[12] = 0;
  const ihdrChunk = createChunk('IHDR', ihdr);

  const scanlineLength = width * 4;
  const rawData = Buffer.alloc(height * (1 + scanlineLength));
  for (let y = 0; y < height; y++) {
    rawData[y * (1 + scanlineLength)] = 0; // Filter: None
    rgbaBuffer.copy(rawData, y * (1 + scanlineLength) + 1, y * scanlineLength, (y + 1) * scanlineLength);
  }

  const compressed = zlib.deflateSync(rawData);
  const idatChunk = createChunk('IDAT', compressed);
  const iendChunk = createChunk('IEND', Buffer.alloc(0));

  return Buffer.concat([header, ihdrChunk, idatChunk, iendChunk]);
}

/**
 * Extracts frames from grid-based spritesheet (Robot)
 */
function extractGridSpritesheet(spritesheetPath, outputDir, animConfig) {
  console.log(`\nProcessing Grid Sheet: ${path.basename(spritesheetPath)}...`);
  const img = decodePNG(spritesheetPath);
  const cellW = animConfig.cellWidth || 512;
  const cellH = animConfig.cellHeight || 384;
  const cols = Math.floor(img.width / cellW);
  const rows = Math.floor(img.height / cellH);

  if (!fs.existsSync(outputDir)) {
    fs.mkdirSync(outputDir, { recursive: true });
  }

  const framesMeta = [];
  let frameIndex = 0;

  for (let r = 0; r < rows; r++) {
    for (let c = 0; c < cols; c++) {
      let minX = cellW, maxX = -1, minY = cellH, maxY = -1, count = 0;
      let sumX = 0, sumY = 0;
      const cellPixels = Buffer.alloc(cellW * cellH * 4);

      for (let y = 0; y < cellH; y++) {
        for (let x = 0; x < cellW; x++) {
          const gx = c * cellW + x;
          const gy = r * cellH + y;
          const srcIdx = (gy * img.width + gx) * 4;
          const dstIdx = (y * cellW + x) * 4;

          const red = img.pixels[srcIdx];
          const green = img.pixels[srcIdx + 1];
          const blue = img.pixels[srcIdx + 2];
          const alpha = img.pixels[srcIdx + 3];

          cellPixels[dstIdx] = red;
          cellPixels[dstIdx + 1] = green;
          cellPixels[dstIdx + 2] = blue;
          cellPixels[dstIdx + 3] = alpha;

          if (alpha > 10) {
            count++;
            sumX += x;
            sumY += y;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
          }
        }
      }

      if (count > 100) {
        const frameFileName = `frame_${String(frameIndex).padStart(3, '0')}.png`;
        const frameFilePath = path.join(outputDir, frameFileName);
        const pngBuf = encodePNG(cellW, cellH, cellPixels);
        fs.writeFileSync(frameFilePath, pngBuf);

        framesMeta.push({
          index: frameIndex,
          file: frameFileName,
          row: r,
          col: c,
          gridSource: { x: c * cellW, y: r * cellH, width: cellW, height: cellH },
          contentBox: {
            minX, maxX, minY, maxY,
            width: maxX - minX + 1,
            height: maxY - minY + 1
          },
          center: { x: +(sumX / count).toFixed(1), y: +(sumY / count).toFixed(1) },
          groundBaseline: maxY,
          pixelCount: count
        });

        frameIndex++;
      } else {
        console.log(`  Skipping empty padding cell at row ${r}, col ${c}`);
      }
    }
  }

  // Check for any extra custom frames dropped into outputDir
  const diskFrames = fs.readdirSync(outputDir).filter(f => /^frame_\d+\.png$/i.test(f)).sort();
  if (diskFrames.length > framesMeta.length) {
    console.log(`  Found ${diskFrames.length - framesMeta.length} additional custom frames on disk in ${outputDir}!`);
    for (let i = framesMeta.length; i < diskFrames.length; i++) {
      const fileName = diskFrames[i];
      const lastMeta = framesMeta[framesMeta.length - 1] || {};
      framesMeta.push({
        index: i,
        file: fileName,
        row: 0,
        col: 0,
        gridSource: lastMeta.gridSource || { x: 0, y: 0, width: cellW, height: cellH },
        contentBox: lastMeta.contentBox || { minX: 0, maxX: cellW, minY: 0, maxY: cellH, width: cellW, height: cellH },
        center: lastMeta.center || { x: cellW / 2, y: cellH / 2 },
        groundBaseline: lastMeta.groundBaseline || cellH,
        pixelCount: 1000
      });
    }
  }

  console.log(`  Extracted ${framesMeta.length} frames to ${outputDir}`);
  return framesMeta;
}

/**
 * Extracts frames from JSON metadata spritesheet (Hooded Blade)
 */
function extractJsonSpritesheet(spritesheetPath, jsonPath, outputDir, animConfig, fxTransformer = null) {
  console.log(`\nProcessing JSON Sheet: ${path.basename(spritesheetPath)}...`);
  const img = decodePNG(spritesheetPath);
  const jsonData = JSON.parse(fs.readFileSync(jsonPath, 'utf8'));

  if (!fs.existsSync(outputDir)) {
    fs.mkdirSync(outputDir, { recursive: true });
  }

  const framesMeta = [];
  const entries = Object.entries(jsonData.frames);

  for (let i = 0; i < entries.length; i++) {
    const [key, f] = entries[i];
    
    // Support both direct properties and nested 'frame' object
    const frameData = f.frame || f;
    const cellX = frameData.x;
    const cellY = frameData.y;
    const cellW = frameData.w;
    const cellH = frameData.h;
    
    let cellPixels = Buffer.alloc(cellW * cellH * 4);

    let minX = cellW, maxX = -1, minY = cellH, maxY = -1, count = 0;
    let sumX = 0, sumY = 0;

    for (let y = 0; y < cellH; y++) {
      for (let x = 0; x < cellW; x++) {
        const gx = cellX + x;
        const gy = cellY + y;
        const srcIdx = (gy * img.width + gx) * 4;
        const dstIdx = (y * cellW + x) * 4;

        const red = img.pixels[srcIdx];
        const green = img.pixels[srcIdx + 1];
        const blue = img.pixels[srcIdx + 2];
        const alpha = img.pixels[srcIdx + 3];

        cellPixels[dstIdx] = red;
        cellPixels[dstIdx + 1] = green;
        cellPixels[dstIdx + 2] = blue;
        cellPixels[dstIdx + 3] = alpha;

        if (alpha > 10) {
          count++;
          sumX += x;
          sumY += y;
          if (x < minX) minX = x;
          if (x > maxX) maxX = x;
          if (y < minY) minY = y;
          if (y > maxY) maxY = y;
        }
      }
    }

    // Apply special visual FX if transformer provided (e.g. Sword Power energy slash!)
    if (fxTransformer) {
      cellPixels = fxTransformer(cellPixels, i, cellW, cellH);
    }

    const frameFileName = `frame_${String(i).padStart(3, '0')}.png`;
    const frameFilePath = path.join(outputDir, frameFileName);
    const pngBuf = encodePNG(cellW, cellH, cellPixels);
    fs.writeFileSync(frameFilePath, pngBuf);

    framesMeta.push({
      index: i,
      file: frameFileName,
      sourceRect: { x: cellX, y: cellY, width: cellW, height: cellH },
      contentBox: {
        minX, maxX, minY, maxY,
        width: maxX - minX + 1,
        height: maxY - minY + 1
      },
      center: { x: count > 0 ? +(sumX / count).toFixed(1) : cellW / 2, y: count > 0 ? +(sumY / count).toFixed(1) : cellH / 2 },
      groundBaseline: maxY,
      pixelCount: count
    });
  }

  // Check for any extra custom frames dropped into outputDir (e.g. frame_010.png, frame_011.png...)
  const diskFrames = fs.readdirSync(outputDir).filter(f => /^frame_\d+\.png$/i.test(f)).sort();
  if (diskFrames.length > framesMeta.length) {
    console.log(`  Found ${diskFrames.length - framesMeta.length} additional custom frames on disk in ${outputDir}!`);
    for (let i = framesMeta.length; i < diskFrames.length; i++) {
      const fileName = diskFrames[i];
      const lastMeta = framesMeta[framesMeta.length - 1] || {};
      framesMeta.push({
        index: i,
        file: fileName,
        sourceRect: lastMeta.sourceRect || { x: 0, y: 0, width: animConfig.cellWidth || 256, height: animConfig.cellHeight || 256 },
        contentBox: lastMeta.contentBox || { minX: 0, maxX: 256, minY: 0, maxY: 256, width: 256, height: 256 },
        center: lastMeta.center || { x: 128, y: 128 },
        groundBaseline: lastMeta.groundBaseline || 256,
        pixelCount: 1000
      });
    }
  }

  console.log(`  Extracted ${framesMeta.length} frames to ${outputDir}`);
  return framesMeta;
}

function runExtraction() {
  const baseDir = path.resolve(__dirname, '..');
  const imagesDir = path.join(baseDir, 'images');
  const outputBase = path.join(baseDir, 'extracted_frames');

  // Character 1: Robot Pet Definitions
  const robotAnimations = {
    idle: {
      name: 'idle',
      sourceFile: path.join(imagesDir, 'idle-spritesheet.png'),
      cellWidth: 512,
      cellHeight: 384,
      fps: 24,
      loop: true,
      nextAnimation: null,
      description: 'Default idle robot breathing and stance'
    },
    kick: {
      name: 'kick',
      sourceFile: path.join(imagesDir, 'kick-spritesheet.png'),
      cellWidth: 512,
      cellHeight: 384,
      fps: 24,
      loop: false,
      nextAnimation: 'idle',
      description: 'Dynamic martial arts kick action'
    },
    punch: {
      name: 'punch',
      sourceFile: path.join(imagesDir, 'punch-spritesheet.png'),
      cellWidth: 512,
      cellHeight: 384,
      fps: 24,
      loop: false,
      nextAnimation: 'idle',
      description: 'Forward punch strike action'
    },
    run: {
      name: 'run',
      sourceFile: path.join(imagesDir, 'run-spritesheet.png'),
      cellWidth: 512,
      cellHeight: 384,
      fps: 24,
      loop: true,
      nextAnimation: null,
      description: 'Forward running sprint cycle'
    }
  };

  // Character 2: Hooded Blade (Sword Master) Definitions
  const hoodedBladeAnimations = {
    idle: {
      name: 'idle',
      sourceFile: path.join(imagesDir, 'hooded-blade-idle.png'),
      jsonFile: path.join(imagesDir, 'hooded-blade-idle.json'),
      cellWidth: 512,
      cellHeight: 512,
      fps: 24,
      loop: true,
      nextAnimation: null,
      description: 'Ninja blade master ready stance'
    },
    run: {
      name: 'run',
      sourceFile: path.join(imagesDir, 'hooded-blade-run.png'),
      jsonFile: path.join(imagesDir, 'hooded-blade-run.json'),
      cellWidth: 512,
      cellHeight: 512,
      fps: 24,
      loop: true,
      nextAnimation: null,
      description: 'Ninja sprint with drawn glowing blade'
    },
    attack: {
      name: 'attack',
      sourceFile: path.join(imagesDir, 'hooded-blade-attack.png'),
      jsonFile: path.join(imagesDir, 'hooded-blade-attack.json'),
      cellWidth: 512,
      cellHeight: 512,
      fps: 24,
      loop: false,
      nextAnimation: 'idle',
      description: 'Quick sword slash combo'
    },
    'sword-power': {
      name: 'sword-power',
      sourceFile: path.join(imagesDir, 'hooded-blade-attack.png'),
      jsonFile: path.join(imagesDir, 'hooded-blade-attack.json'),
      cellWidth: 512,
      cellHeight: 512,
      fps: 24,
      loop: false,
      nextAnimation: 'idle',
      fxTransformer: applySwordPowerFx,
      description: 'Unleashed Sword Power: Charging aura and blazing emerald energy wave slash!'
    },
    jump: {
      name: 'jump',
      sourceFile: path.join(imagesDir, 'hooded-blade-jump.png'),
      jsonFile: path.join(imagesDir, 'hooded-blade-jump.json'),
      cellWidth: 512,
      cellHeight: 512,
      fps: 16,
      loop: false,
      nextAnimation: 'idle',
      description: 'High acrobatic leap jump'
    }
  };

  // Character 3: Lantern Samurai
  const lanternSamuraiAnimations = {
    idle: { name: 'idle', sourceFile: path.join(imagesDir, 'lantern-samurai-idle.png'), jsonFile: path.join(imagesDir, 'lantern-samurai-idle.json'), fps: 12, loop: true, nextAnimation: null, description: 'Lantern samurai standing idle' },
    walk: { name: 'walk', sourceFile: path.join(imagesDir, 'lantern-samurai-walk.png'), jsonFile: path.join(imagesDir, 'lantern-samurai-walk.json'), fps: 12, loop: true, nextAnimation: null, description: 'Lantern samurai walking' },
    iaijutsu: { name: 'iaijutsu', sourceFile: path.join(imagesDir, 'lantern-samurai-iaijutsu.png'), jsonFile: path.join(imagesDir, 'lantern-samurai-iaijutsu.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Lantern samurai iaijutsu strike' },
    parry: { name: 'parry', sourceFile: path.join(imagesDir, 'lantern-samurai-parry.png'), jsonFile: path.join(imagesDir, 'lantern-samurai-parry.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Lantern samurai parry stance' },
    death: { name: 'death', sourceFile: path.join(imagesDir, 'lantern-samurai-death.png'), jsonFile: path.join(imagesDir, 'lantern-samurai-death.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Lantern samurai defeat' }
  };

  // Character 4: Mech Bot
  const mechBotAnimations = {
    idle: { name: 'idle', sourceFile: path.join(imagesDir, 'mech-bot-idle.png'), jsonFile: path.join(imagesDir, 'mech-bot-idle.json'), fps: 10, loop: true, nextAnimation: null, description: 'Mech bot idle stance' },
    march: { name: 'march', sourceFile: path.join(imagesDir, 'mech-bot-march.png'), jsonFile: path.join(imagesDir, 'mech-bot-march.json'), fps: 12, loop: true, nextAnimation: null, description: 'Mech bot marching' },
    laser: { name: 'laser', sourceFile: path.join(imagesDir, 'mech-bot-laser.png'), jsonFile: path.join(imagesDir, 'mech-bot-laser.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Mech bot laser fire' },
    overheat: { name: 'overheat', sourceFile: path.join(imagesDir, 'mech-bot-overheat.png'), jsonFile: path.join(imagesDir, 'mech-bot-overheat.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Mech bot overheating' },
    shutdown: { name: 'shutdown', sourceFile: path.join(imagesDir, 'mech-bot-shutdown.png'), jsonFile: path.join(imagesDir, 'mech-bot-shutdown.json'), fps: 10, loop: false, nextAnimation: 'idle', description: 'Mech bot shutdown' }
  };

  // Character 5: Moss Knight
  const mossKnightAnimations = {
    idle: { name: 'idle', sourceFile: path.join(imagesDir, 'moss-knight-idle.png'), jsonFile: path.join(imagesDir, 'moss-knight-idle.json'), fps: 12, loop: true, nextAnimation: null, description: 'Moss knight idle' },
    walk: { name: 'walk', sourceFile: path.join(imagesDir, 'moss-knight-walk.png'), jsonFile: path.join(imagesDir, 'moss-knight-walk.json'), fps: 12, loop: true, nextAnimation: null, description: 'Moss knight walking' },
    attack: { name: 'attack', sourceFile: path.join(imagesDir, 'moss-knight-attack.png'), jsonFile: path.join(imagesDir, 'moss-knight-attack.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Moss knight sword attack' },
    jump: { name: 'jump', sourceFile: path.join(imagesDir, 'moss-knight-jump.png'), jsonFile: path.join(imagesDir, 'moss-knight-jump.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Moss knight jump' },
    roll: { name: 'roll', sourceFile: path.join(imagesDir, 'moss-knight-roll.png'), jsonFile: path.join(imagesDir, 'moss-knight-roll.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Moss knight roll' },
    hurt: { name: 'hurt', sourceFile: path.join(imagesDir, 'moss-knight-hurt.png'), jsonFile: path.join(imagesDir, 'moss-knight-hurt.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Moss knight hurt' },
    death: { name: 'death', sourceFile: path.join(imagesDir, 'moss-knight-death.png'), jsonFile: path.join(imagesDir, 'moss-knight-death.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Moss knight death' }
  };

  // Character 6: Cyberpunk Ninja
  const cyberpunkNinjaAnimations = {
    idle: { name: 'idle', sourceFile: path.join(imagesDir, 'cyberpunk-ninja-idle.png'), jsonFile: path.join(imagesDir, 'cyberpunk-ninja-idle.json'), fps: 12, loop: true, nextAnimation: null, description: 'Cyberpunk ninja idle' },
    run: { name: 'run', sourceFile: path.join(imagesDir, 'cyberpunk-ninja-run.png'), jsonFile: path.join(imagesDir, 'cyberpunk-ninja-run.json'), fps: 14, loop: true, nextAnimation: null, description: 'Cyberpunk ninja running' },
    slash: { name: 'slash', sourceFile: path.join(imagesDir, 'cyberpunk-ninja-slash.png'), jsonFile: path.join(imagesDir, 'cyberpunk-ninja-slash.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Cyberpunk ninja neon slash' },
    jump: { name: 'jump', sourceFile: path.join(imagesDir, 'cyberpunk-ninja-jump.png'), jsonFile: path.join(imagesDir, 'cyberpunk-ninja-jump.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Cyberpunk ninja jump' },
    hurt: { name: 'hurt', sourceFile: path.join(imagesDir, 'cyberpunk-ninja-hurt.png'), jsonFile: path.join(imagesDir, 'cyberpunk-ninja-hurt.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Cyberpunk ninja hurt' },
    death: { name: 'death', sourceFile: path.join(imagesDir, 'cyberpunk-ninja-death.png'), jsonFile: path.join(imagesDir, 'cyberpunk-ninja-death.json'), fps: 12, loop: false, nextAnimation: 'idle', description: 'Cyberpunk ninja death' }
  };

  // Multi-character configuration system
  const fullConfig = {
    version: '2.0.0',
    defaultCharacter: 'hooded-blade',
    characters: {
      robot: {
        id: 'robot',
        name: 'Robot Pet',
        description: 'Bipedal combat robot with kick, punch, and sprint abilities',
        frameDimensions: { width: 512, height: 384 },
        globalAnchor: { x: 220, y: 320 },
        facing: 'right',
        themeColor: '#38BDF8',
        eyeHealthHeader: '🤖 Robot Assistant: Optical Protocol',
        eyeHealthQuote: '20 minutes of screen time detected! Optical sensors recommend resting your human eyes: look 20 feet away for 20 seconds. 🔭',
        defaultAnimation: 'idle',
        locomotionAnimation: 'run',
        primaryAction: 'kick',
        secondaryAction: 'punch',
        animations: {}
      },
      'hooded-blade': {
        id: 'hooded-blade',
        name: 'Hooded Blade',
        description: 'Blade master with glowing sword, leap jump, and unleashed Sword Power',
        frameDimensions: { width: 512, height: 512 },
        globalAnchor: { x: 256, y: 465 },
        facing: 'right',
        themeColor: '#10B981',
        eyeHealthHeader: '🥷 Blade Master: Eye Care Stance',
        eyeHealthQuote: '20 minutes of focus have passed! Rest your warrior vision — gaze at an object 20 feet into the horizon for 20 seconds to keep your sight razor sharp! 🍃',
        defaultAnimation: 'idle',
        locomotionAnimation: 'run',
        primaryAction: 'sword-power',
        secondaryAction: 'attack',
        animations: {}
      },
      'lantern-samurai': {
        id: 'lantern-samurai',
        name: 'Lantern Samurai',
        description: 'A traditional samurai with a glowing lantern and deadly iaijutsu',
        frameDimensions: { width: 256, height: 256 },
        globalAnchor: { x: 128, y: 224 },
        facing: 'right',
        themeColor: '#F59E0B',
        eyeHealthHeader: '🏮 Lantern Samurai: Inner Horizon Rest',
        eyeHealthQuote: '20 minutes of discipline! Lower thy blade and look 20 feet into the distance for 20 seconds to restore tranquil vision. 🏮',
        defaultAnimation: 'idle',
        locomotionAnimation: 'walk',
        primaryAction: 'iaijutsu',
        secondaryAction: 'parry',
        animations: {}
      },
      'mech-bot': {
        id: 'mech-bot',
        name: 'Mech Bot',
        description: 'Advanced heavy combat mech with laser weaponry',
        frameDimensions: { width: 256, height: 256 },
        globalAnchor: { x: 128, y: 224 },
        facing: 'right',
        themeColor: '#EF4444',
        eyeHealthHeader: '🦾 Mech Bot: Sensor Thermal Vent',
        eyeHealthQuote: '20 minutes continuous combat operation! Realign optical sensors 20 feet away for 20 seconds to prevent core overheat. 🔥',
        defaultAnimation: 'idle',
        locomotionAnimation: 'march',
        primaryAction: 'laser',
        secondaryAction: 'overheat',
        animations: {}
      },
      'moss-knight': {
        id: 'moss-knight',
        name: 'Moss Knight',
        description: 'Ancient knight covered in moss, protector of the forest',
        frameDimensions: { width: 256, height: 256 },
        globalAnchor: { x: 128, y: 224 },
        facing: 'right',
        themeColor: '#22C55E',
        eyeHealthHeader: '🌿 Moss Knight: Ancient Canopy Rest',
        eyeHealthQuote: '20 minutes guarding the realm! Rest thy weary eyes upon distant greenery 20 feet away for 20 seconds. 🌿',
        defaultAnimation: 'idle',
        locomotionAnimation: 'walk',
        primaryAction: 'attack',
        secondaryAction: 'roll',
        animations: {}
      },
      'cyberpunk-ninja': {
        id: 'cyberpunk-ninja',
        name: 'Cyberpunk Ninja',
        description: 'Neon-infused ninja from the future with high-speed strikes',
        frameDimensions: { width: 256, height: 256 },
        globalAnchor: { x: 128, y: 224 },
        facing: 'right',
        themeColor: '#A855F7',
        eyeHealthHeader: '🧬 Cyberpunk Ninja: Optics Calibration',
        eyeHealthQuote: '20 minutes in cyberspace! Gaze at the neon horizon 20 feet away for 20 seconds to calibrate optical sensors. ⚡',
        defaultAnimation: 'idle',
        locomotionAnimation: 'run',
        primaryAction: 'slash',
        secondaryAction: 'jump',
        animations: {}
      }
    },
    // Backwards compatibility mappings for original single-character readers
    globalAnchor: { x: 256, y: 465 },
    frameDimensions: { width: 512, height: 512 },
    defaultAnimation: 'idle',
    animations: {}
  };

  // 1. Extract Robot
  console.log('=== EXTRACTING ROBOT CHARACTER ===');
  for (const [key, anim] of Object.entries(robotAnimations)) {
    if (!fs.existsSync(anim.sourceFile)) continue;
    const animOutputDir = path.join(outputBase, 'robot', key);
    const frames = extractGridSpritesheet(anim.sourceFile, animOutputDir, anim);

    fullConfig.characters.robot.animations[key] = {
      name: anim.name,
      description: anim.description,
      fps: anim.fps,
      durationMs: Math.round((frames.length / anim.fps) * 1000),
      loop: anim.loop,
      nextAnimation: anim.nextAnimation,
      totalFrames: frames.length,
      frameSequence: frames.map(f => f.index),
      framesDir: `extracted_frames/robot/${key}`,
      frames: frames
    };
  }

  // 2. Extract Hooded Blade
  console.log('\n=== EXTRACTING HOODED BLADE CHARACTER & SWORD POWER ===');
  for (const [key, anim] of Object.entries(hoodedBladeAnimations)) {
    if (!fs.existsSync(anim.sourceFile) || !fs.existsSync(anim.jsonFile)) continue;
    const animOutputDir = path.join(outputBase, 'hooded-blade', key);
    const frames = extractJsonSpritesheet(anim.sourceFile, anim.jsonFile, animOutputDir, anim, anim.fxTransformer);

    fullConfig.characters['hooded-blade'].animations[key] = {
      name: anim.name,
      description: anim.description,
      fps: anim.fps,
      durationMs: Math.round((frames.length / anim.fps) * 1000),
      loop: anim.loop,
      nextAnimation: anim.nextAnimation,
      totalFrames: frames.length,
      frameSequence: frames.map(f => f.index),
      framesDir: `extracted_frames/hooded-blade/${key}`,
      frames: frames
    };
  }

  // 3. Extract Lantern Samurai
  console.log('\n=== EXTRACTING LANTERN SAMURAI ===');
  for (const [key, anim] of Object.entries(lanternSamuraiAnimations)) {
    if (!fs.existsSync(anim.sourceFile) || !fs.existsSync(anim.jsonFile)) continue;
    const animOutputDir = path.join(outputBase, 'lantern-samurai', key);
    const frames = extractJsonSpritesheet(anim.sourceFile, anim.jsonFile, animOutputDir, anim);

    fullConfig.characters['lantern-samurai'].animations[key] = {
      name: anim.name,
      description: anim.description,
      fps: anim.fps,
      durationMs: Math.round((frames.length / anim.fps) * 1000),
      loop: anim.loop,
      nextAnimation: anim.nextAnimation,
      totalFrames: frames.length,
      frameSequence: frames.map(f => f.index),
      framesDir: `extracted_frames/lantern-samurai/${key}`,
      frames: frames
    };
  }
  if (fullConfig.characters['lantern-samurai'].animations['walk']) {
    fullConfig.characters['lantern-samurai'].animations['run'] = {
      ...fullConfig.characters['lantern-samurai'].animations['walk'],
      name: 'run',
      fps: 18
    };
  }
  if (fullConfig.characters['lantern-samurai'].animations['iaijutsu']) {
    fullConfig.characters['lantern-samurai'].animations['attack'] = {
      ...fullConfig.characters['lantern-samurai'].animations['iaijutsu'],
      name: 'attack'
    };
  }

  // 4. Extract Mech Bot
  console.log('\n=== EXTRACTING MECH BOT ===');
  for (const [key, anim] of Object.entries(mechBotAnimations)) {
    if (!fs.existsSync(anim.sourceFile) || !fs.existsSync(anim.jsonFile)) continue;
    const animOutputDir = path.join(outputBase, 'mech-bot', key);
    const frames = extractJsonSpritesheet(anim.sourceFile, anim.jsonFile, animOutputDir, anim);

    fullConfig.characters['mech-bot'].animations[key] = {
      name: anim.name,
      description: anim.description,
      fps: anim.fps,
      durationMs: Math.round((frames.length / anim.fps) * 1000),
      loop: anim.loop,
      nextAnimation: anim.nextAnimation,
      totalFrames: frames.length,
      frameSequence: frames.map(f => f.index),
      framesDir: `extracted_frames/mech-bot/${key}`,
      frames: frames
    };
  }
  if (fullConfig.characters['mech-bot'].animations['march']) {
    fullConfig.characters['mech-bot'].animations['walk'] = {
      ...fullConfig.characters['mech-bot'].animations['march'],
      name: 'walk',
      fps: 12
    };
    fullConfig.characters['mech-bot'].animations['run'] = {
      ...fullConfig.characters['mech-bot'].animations['march'],
      name: 'run',
      fps: 16
    };
  }
  if (fullConfig.characters['mech-bot'].animations['laser']) {
    fullConfig.characters['mech-bot'].animations['attack'] = {
      ...fullConfig.characters['mech-bot'].animations['laser'],
      name: 'attack'
    };
  }
  if (fullConfig.characters['mech-bot'].animations['shutdown']) {
    fullConfig.characters['mech-bot'].animations['death'] = {
      ...fullConfig.characters['mech-bot'].animations['shutdown'],
      name: 'death'
    };
  }

  // 5. Extract Moss Knight
  console.log('\n=== EXTRACTING MOSS KNIGHT ===');
  for (const [key, anim] of Object.entries(mossKnightAnimations)) {
    if (!fs.existsSync(anim.sourceFile) || !fs.existsSync(anim.jsonFile)) continue;
    const animOutputDir = path.join(outputBase, 'moss-knight', key);
    const frames = extractJsonSpritesheet(anim.sourceFile, anim.jsonFile, animOutputDir, anim);

    fullConfig.characters['moss-knight'].animations[key] = {
      name: anim.name,
      description: anim.description,
      fps: anim.fps,
      durationMs: Math.round((frames.length / anim.fps) * 1000),
      loop: anim.loop,
      nextAnimation: anim.nextAnimation,
      totalFrames: frames.length,
      frameSequence: frames.map(f => f.index),
      framesDir: `extracted_frames/moss-knight/${key}`,
      frames: frames
    };
  }
  if (fullConfig.characters['moss-knight'].animations['walk']) {
    fullConfig.characters['moss-knight'].animations['run'] = {
      ...fullConfig.characters['moss-knight'].animations['walk'],
      name: 'run',
      fps: 18
    };
  }

  // 6. Extract Cyberpunk Ninja
  console.log('\n=== EXTRACTING CYBERPUNK NINJA ===');
  for (const [key, anim] of Object.entries(cyberpunkNinjaAnimations)) {
    if (!fs.existsSync(anim.sourceFile) || !fs.existsSync(anim.jsonFile)) continue;
    const animOutputDir = path.join(outputBase, 'cyberpunk-ninja', key);
    const frames = extractJsonSpritesheet(anim.sourceFile, anim.jsonFile, animOutputDir, anim);

    fullConfig.characters['cyberpunk-ninja'].animations[key] = {
      name: anim.name,
      description: anim.description,
      fps: anim.fps,
      durationMs: Math.round((frames.length / anim.fps) * 1000),
      loop: anim.loop,
      nextAnimation: anim.nextAnimation,
      totalFrames: frames.length,
      frameSequence: frames.map(f => f.index),
      framesDir: `extracted_frames/cyberpunk-ninja/${key}`,
      frames: frames
    };
  }
  if (fullConfig.characters['cyberpunk-ninja'].animations['run']) {
    fullConfig.characters['cyberpunk-ninja'].animations['walk'] = {
      ...fullConfig.characters['cyberpunk-ninja'].animations['run'],
      name: 'walk',
      fps: 10
    };
  }
  if (fullConfig.characters['cyberpunk-ninja'].animations['slash']) {
    fullConfig.characters['cyberpunk-ninja'].animations['attack'] = {
      ...fullConfig.characters['cyberpunk-ninja'].animations['slash'],
      name: 'attack'
    };
  }

  // 7. Dynamic Character Discovery: scan extracted_frames for any new character dropped by user
  if (fs.existsSync(outputBase)) {
    const legacyIgnored = new Set(['idle', 'kick', 'punch', 'run']);
    const customDirs = fs.readdirSync(outputBase, { withFileTypes: true })
      .filter(d => d.isDirectory() && !fullConfig.characters[d.name] && !legacyIgnored.has(d.name.toLowerCase()));

    for (const dir of customDirs) {
      const charId = dir.name;
      const charDir = path.join(outputBase, charId);
      console.log(`\n=== AUTO-DISCOVERING DYNAMIC CHARACTER: ${charId} ===`);

      let meta = {};
      const metaFile = path.join(charDir, 'character.json');
      if (fs.existsSync(metaFile)) {
        try { meta = JSON.parse(fs.readFileSync(metaFile, 'utf8')); } catch (e) {}
      }

      const formattedName = meta.name || charId.split(/[-_]/).map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
      const animDirs = fs.readdirSync(charDir, { withFileTypes: true })
        .filter(d => d.isDirectory());

      const charAnimations = {};
      for (const ad of animDirs) {
        const animKey = ad.name;
        const animPath = path.join(charDir, animKey);
        const frameFiles = fs.readdirSync(animPath).filter(f => f.endsWith('.png')).sort();
        if (frameFiles.length === 0) continue;

        const isLoop = (animKey === 'idle' || animKey === 'walk' || animKey === 'run' || animKey === 'march' || animKey === 'fly');
        charAnimations[animKey] = {
          name: animKey,
          description: `${formattedName} ${animKey} animation`,
          fps: meta.fps || (isLoop ? 12 : 12),
          durationMs: Math.round((frameFiles.length / 12) * 1000),
          loop: isLoop,
          nextAnimation: isLoop ? null : 'idle',
          totalFrames: frameFiles.length,
          frameSequence: frameFiles.map((_, i) => i),
          framesDir: `extracted_frames/${charId}/${animKey}`,
          frames: frameFiles.map((f, i) => ({ index: i, file: f }))
        };
      }

      if (Object.keys(charAnimations).length > 0) {
        const animKeys = Object.keys(charAnimations);
        const defaultAnim = charAnimations['idle'] ? 'idle' : animKeys[0];
        const locomotion = animKeys.find(k => ['run', 'walk', 'march', 'fly', 'glide'].includes(k)) || defaultAnim;
        const actionPool = animKeys.filter(k => k !== 'idle' && k !== locomotion);
        const primary = meta.primaryAction || (actionPool[0] || defaultAnim);
        const secondary = meta.secondaryAction || (actionPool[1] || primary);

        fullConfig.characters[charId] = {
          id: charId,
          name: formattedName,
          description: meta.description || `Custom companion: ${formattedName}`,
          frameDimensions: meta.frameDimensions || { width: 256, height: 256 },
          globalAnchor: meta.globalAnchor || { x: 128, y: 224 },
          facing: meta.facing || 'right',
          themeColor: meta.themeColor || '#38BDF8',
          eyeHealthHeader: meta.eyeHealthHeader || `🌟 ${formattedName}: Eye Care Break`,
          eyeHealthQuote: meta.eyeHealthQuote || `${formattedName} reminds you: 20 minutes of screen time passed! Rest your eyes 20 feet away for 20 seconds. ✨`,
          defaultAnimation: defaultAnim,
          locomotionAnimation: locomotion,
          primaryAction: primary,
          secondaryAction: secondary,
          animations: charAnimations
        };
        console.log(`✅ Dynamically added ${formattedName} with ${animKeys.length} animations`);
      }
    }
  }

  // 8. Auto-discover any extra action folders inside existing characters (e.g. mech-bot/wakeup)
  if (fs.existsSync(outputBase)) {
    for (const [charId, charData] of Object.entries(fullConfig.characters)) {
      const charDir = path.join(outputBase, charId);
      if (!fs.existsSync(charDir)) continue;
      const subDirs = fs.readdirSync(charDir, { withFileTypes: true }).filter(d => d.isDirectory());
      for (const sd of subDirs) {
        const animKey = sd.name;
        if (!charData.animations[animKey]) {
          const animPath = path.join(charDir, animKey);
          const frameFiles = fs.readdirSync(animPath).filter(f => f.endsWith('.png')).sort();
          if (frameFiles.length === 0) continue;
          console.log(`\n=== AUTO-DISCOVERED NEW ACTION FOLDER '${animKey}' FOR '${charId}' (${frameFiles.length} frames) ===`);
          const isLoop = (animKey === 'idle' || animKey === 'walk' || animKey === 'run' || animKey === 'march' || animKey === 'fly');
          charData.animations[animKey] = {
            name: animKey,
            description: `${charData.name} ${animKey} action`,
            fps: 12,
            durationMs: Math.round((frameFiles.length / 12) * 1000),
            loop: isLoop,
            nextAnimation: isLoop ? null : 'idle',
            totalFrames: frameFiles.length,
            frameSequence: frameFiles.map((_, i) => i),
            framesDir: `extracted_frames/${charId}/${animKey}`,
            frames: frameFiles.map((f, i) => ({ index: i, file: f }))
          };
        }
      }
    }
  }

  // Set default top-level animations pointing to hooded-blade for backwards compat
  fullConfig.animations = fullConfig.characters['hooded-blade'].animations;

  const configPath = path.join(baseDir, 'animation-config.json');
  fs.writeFileSync(configPath, JSON.stringify(fullConfig, null, 2));

  console.log(`\n🎉 Generated configuration for both characters: ${configPath}`);
  return fullConfig;
}

if (require.main === module) {
  runExtraction();
}

module.exports = {
  decodePNG,
  encodePNG,
  runExtraction
};
