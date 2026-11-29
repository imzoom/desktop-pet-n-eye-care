// Web Desktop Pet Client - Multi-Character & Sword Power Studio
document.addEventListener('DOMContentLoaded', async () => {
  const canvas = document.getElementById('petCanvas');
  const ctx = canvas.getContext('2d');
  const stageWrapper = document.getElementById('stageWrapper');

  // UI Elements
  const charSelect = document.getElementById('charSelect');
  const currentAnimBadge = document.getElementById('currentAnimBadge');
  const lblFrame = document.getElementById('lblFrame');
  const lblTime = document.getElementById('lblTime');
  const lblFps = document.getElementById('lblFps');
  const lblScale = document.getElementById('lblScale');
  const sliderFps = document.getElementById('sliderFps');
  const sliderScale = document.getElementById('sliderScale');
  const chkAutonomous = document.getElementById('chkAutonomous');
  const chkLoop = document.getElementById('chkLoop');
  const chkDebug = document.getElementById('chkDebug');
  const txtSequence = document.getElementById('txtSequence');
  const btnPlayPause = document.getElementById('btnPlayPause');
  const btnStepPrev = document.getElementById('btnStepPrev');
  const btnStepNext = document.getElementById('btnStepNext');
  const btnApplySeq = document.getElementById('btnApplySeq');
  const btnResetSeq = document.getElementById('btnResetSeq');
  const bgSelect = document.getElementById('bgSelect');
  const actionButtonsContainer = document.getElementById('actionButtonsContainer');
  const actionHint = document.getElementById('actionHint');

  // Inspector Elements
  const metaChar = document.getElementById('metaChar');
  const metaAnim = document.getElementById('metaAnim');
  const metaFile = document.getElementById('metaFile');
  const metaBaseline = document.getElementById('metaBaseline');

  // Load configuration
  const response = await fetch('../animation-config.json');
  const config = await response.json();

  let activeCharacterId = config.defaultCharacter || 'hooded-blade';
  let activeCharDef = config.characters ? config.characters[activeCharacterId] : config;

  // Dynamically populate character selector
  if (charSelect && config.characters) {
    charSelect.innerHTML = '';
    const iconMap = {
      'hooded-blade': '🥷',
      'robot': '🤖',
      'cyberpunk-ninja': '🧬',
      'moss-knight': '🌿',
      'mech-bot': '🦾',
      'lantern-samurai': '🏮'
    };
    for (const [id, char] of Object.entries(config.characters)) {
      const opt = document.createElement('option');
      opt.value = id;
      const lower = (id + ' ' + (char.name || '')).toLowerCase();
      let icon = iconMap[id];
      if (!icon) {
        if (lower.includes('ninja') || lower.includes('blade')) icon = '🥷';
        else if (lower.includes('robot')) icon = '🤖';
        else if (lower.includes('mech')) icon = '🦾';
        else if (lower.includes('samurai') || lower.includes('lantern')) icon = '🏮';
        else if (lower.includes('knight') || lower.includes('moss')) icon = '🌿';
        else if (lower.includes('wizard') || lower.includes('mage')) icon = '🧙';
        else if (lower.includes('dragon')) icon = '🐉';
        else icon = '✨';
      }
      opt.textContent = `${icon} ${char.name || id}`;
      charSelect.appendChild(opt);
    }
    charSelect.value = activeCharacterId;
  }

  // Preload frames for all characters
  const imageCache = new Map();
  async function preloadAllFrames() {
    const promises = [];
    const characters = config.characters || { [activeCharacterId]: config };

    for (const [charId, character] of Object.entries(characters)) {
      for (const [animKey, anim] of Object.entries(character.animations)) {
        for (const frame of anim.frames) {
          const img = new Image();
          const src = `../${anim.framesDir}/${frame.file}`;
          img.src = src;
          const p = new Promise(resolve => {
            img.onload = () => {
              imageCache.set(`${charId}:${animKey}:${frame.index}`, img);
              resolve();
            };
            img.onerror = () => resolve();
          });
          promises.push(p);
        }
      }
    }
    await Promise.all(promises);
  }

  await preloadAllFrames();

  // Create controller
  let controller = new SpriteAnimationController(activeCharDef);

  let currentScale = 0.5;
  canvas.style.transform = 'scale(0.5)';
  let showDebug = false;
  let characterOffset = { x: 0, y: 0 };
  let isDragging = false;
  let dragStart = { x: 0, y: 0 };

  // Autonomous Roaming State - Active & Lively Pacing
  let isAutonomous = true;
  let idleCountdown = Math.floor(Math.random() * 60 + 40); // 2 to 4 seconds of idle
  let runCountdown = 0;
  let targetPos = { x: 0, y: 0 };
  let moveSpeed = { x: 4.5, y: 1.5 };
  let facingLeft = false;

  function pickNewRunDestination() {
    targetPos.x = (Math.random() - 0.5) * 360;
    targetPos.y = (Math.random() - 0.5) * 120;
    moveSpeed.x = Math.random() * 2.0 + 4.5; // Brisk and visible movement
    moveSpeed.y = Math.random() * 1.5 + 1.2;
    runCountdown = Math.floor(Math.random() * 50 + 40);
  }

  function playRandomActionForCharacter() {
    const char = config.characters[activeCharacterId];
    if (!char || !char.animations) return;

    const locomotion = char.locomotionAnimation || 'run';
    const actions = Object.keys(char.animations).filter(a => a !== 'idle' && a !== locomotion);
    if (actions.length === 0) {
      idleCountdown = Math.floor(Math.random() * 30 + 25);
      controller.play('idle');
      return;
    }
    const chosen = actions[Math.floor(Math.random() * actions.length)];
    controller.play(chosen);
  }

  function handleAutonomousLogic() {
    if (!isAutonomous || isDragging) return;

    const animName = controller.currentAnimation?.name || 'idle';
    const char = config.characters[activeCharacterId];
    const locomotion = char?.locomotionAnimation || 'run';
    const isMoving = (animName === locomotion || animName === 'run' || animName === 'walk' || animName === 'march' || animName === 'fly');

    if (animName === 'roll') {
      characterOffset.x = Math.max(-200, Math.min(200, characterOffset.x + (facingLeft ? -3.5 : 3.5)));
      return;
    }

    if (isMoving) {
      const dx = targetPos.x - characterOffset.x;
      const dy = targetPos.y - characterOffset.y;
      const dist = Math.hypot(dx, dy);

      if (dist > 8 && runCountdown > 0) {
        runCountdown--;
        const stepX = Math.sign(dx) * Math.min(Math.abs(dx), moveSpeed.x);
        const stepY = Math.sign(dy) * Math.min(Math.abs(dy), moveSpeed.y);

        if (stepX < -0.5) facingLeft = true;
        else if (stepX > 0.5) facingLeft = false;

        characterOffset.x = Math.max(-200, Math.min(200, characterOffset.x + stepX));
        characterOffset.y = Math.max(-80, Math.min(80, characterOffset.y + stepY));
      } else {
        const roll = Math.random() * 100;
        if (roll < 75) {
          playRandomActionForCharacter();
        } else {
          idleCountdown = Math.floor(Math.random() * 30 + 25);
          controller.play('idle');
        }
      }
    } else if (animName === 'idle') {
      idleCountdown--;
      if (idleCountdown <= 0) {
        const roll = Math.random() * 100;
        if (roll < 65) {
          pickNewRunDestination();
          controller.play(locomotion);
        } else {
          playRandomActionForCharacter();
        }
      }
    }
  }

  function renderActionButtons() {
    actionButtonsContainer.innerHTML = '';
    const char = config.characters[activeCharacterId];
    if (!char) return;

    const anims = Object.keys(char.animations);
    const locomotion = char.locomotionAnimation || 'run';
    const primary = char.primaryAction || 'attack';
    const secondary = char.secondaryAction || 'attack';

    const labelMap = {
      'idle': '🧍 Idle Stance',
      'run': '🏃 Run Sprint',
      'walk': '🚶 Walk',
      'march': '🦾 March',
      'sword-power': '⚡ Sword Power',
      'attack': '⚔️ Attack',
      'kick': '🥋 Kick Action',
      'punch': '🥊 Punch Action',
      'jump': '🦘 Leap Jump',
      'slash': '⚡ Neon Slash',
      'roll': '🔄 Roll Dodge',
      'hurt': '💥 Hurt',
      'death': '💀 Defeat',
      'iaijutsu': '🏮 Iaijutsu Strike',
      'parry': '🛡️ Parry Blade',
      'laser': '🔴 Laser Cannon',
      'overheat': '🔥 Overheat',
      'shutdown': '💤 Shutdown'
    };

    const formatLabel = (id) => {
      if (labelMap[id]) return labelMap[id];
      const words = id.split(/[-_]/).map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
      return `✨ ${words}`;
    };

    const actionsToRender = [];
    const shown = new Set();

    // 1. Primary action
    if (anims.includes(primary)) {
      actionsToRender.push({ id: primary, label: formatLabel(primary), primary: true });
      shown.add(primary);
    }
    // 2. Secondary action
    if (anims.includes(secondary) && !shown.has(secondary)) {
      actionsToRender.push({ id: secondary, label: formatLabel(secondary) });
      shown.add(secondary);
    }
    // 3. Other distinct actions
    for (const a of anims) {
      if (!shown.has(a) && a !== 'idle' && a !== locomotion) {
        actionsToRender.push({ id: a, label: formatLabel(a) });
        shown.add(a);
      }
    }
    // 4. Locomotion
    if (anims.includes(locomotion) && !shown.has(locomotion)) {
      actionsToRender.push({ id: locomotion, label: formatLabel(locomotion) });
      shown.add(locomotion);
    }
    // 5. Idle
    actionsToRender.push({ id: 'idle', label: formatLabel('idle') });

    actionHint.innerHTML = `* Note: <strong>${formatLabel(primary)}</strong> and other actions smoothly transition back to <strong>Idle</strong>.`;

    for (const def of actionsToRender) {
      const btn = document.createElement('button');
      btn.id = `btnAct_${def.id}`;
      btn.textContent = def.label;
      if (def.primary) btn.classList.add('primary');
      if (def.id === 'idle') btn.classList.add('active-anim');

      btn.addEventListener('click', () => {
        if (def.id === locomotion || def.id === 'run' || def.id === 'walk' || def.id === 'march') {
          pickNewRunDestination();
        }
        controller.play(def.id);
      });
      actionButtonsContainer.appendChild(btn);
    }
  }

  function updateActionButtonsHighlight(activeName) {
    currentAnimBadge.textContent = activeName.toUpperCase();
    const buttons = actionButtonsContainer.querySelectorAll('button');
    buttons.forEach(btn => {
      if (btn.id === `btnAct_${activeName}`) {
        btn.classList.add('active-anim');
      } else {
        btn.classList.remove('active-anim');
      }
    });

    const anim = controller.getAnimation(activeName);
    if (anim) {
      chkLoop.checked = anim.loop;
      sliderFps.value = anim.fps;
      lblFps.textContent = `${anim.fps} FPS`;
      txtSequence.value = anim.frameSequence.join(', ');
    }
  }

  function switchActiveCharacter(charId) {
    if (!config.characters || !config.characters[charId]) return;
    activeCharacterId = charId;
    activeCharDef = config.characters[charId];
    charSelect.value = charId;
    facingLeft = false;

    metaChar.textContent = activeCharDef.name;
    controller.loadConfig(activeCharDef);
    renderActionButtons();

    idleCountdown = Math.floor(Math.random() * 25 + 20);
    controller.play(activeCharDef.defaultAnimation || 'idle');
  }

  // Draw current frame on canvas
  function renderFrame(frameData) {
    if (!frameData) return;
    const { animationName, frameIndex, sequenceIndex, totalSequenceFrames, meta, anchor } = frameData;

    handleAutonomousLogic();

    ctx.clearRect(0, 0, canvas.width, canvas.height);

    const img = imageCache.get(`${activeCharacterId}:${animationName}:${frameIndex}`);
    if (img) {
      ctx.save();
      ctx.translate(characterOffset.x + canvas.width / 2, characterOffset.y + canvas.height / 2);
      const naturalLeft = (activeCharDef?.facing === 'left');
      const scaleX = naturalLeft ? (facingLeft ? 1 : -1) : (facingLeft ? -1 : 1);
      ctx.scale(scaleX, 1);
      ctx.drawImage(img, -canvas.width / 2, -canvas.height / 2, canvas.width, canvas.height);

      if (showDebug && meta) {
        ctx.strokeStyle = '#ef4444';
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(-canvas.width / 2, anchor.y - canvas.height / 2);
        ctx.lineTo(canvas.width / 2, anchor.y - canvas.height / 2);
        ctx.stroke();

        ctx.strokeStyle = '#38bdf8';
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(anchor.x - canvas.width / 2, anchor.y - canvas.height / 2, 6, 0, Math.PI * 2);
        ctx.stroke();
      }
      ctx.restore();
    }

    lblFrame.textContent = `${sequenceIndex + 1} / ${totalSequenceFrames}`;
    const duration = (totalSequenceFrames / (controller.currentAnimation?.fps || 24)).toFixed(1);
    const currentTime = (sequenceIndex / (controller.currentAnimation?.fps || 24)).toFixed(2);
    lblTime.textContent = `${currentTime}s / ${duration}s`;

    metaAnim.textContent = animationName;
    metaFile.textContent = meta ? meta.file : `frame_${frameIndex}.png`;
    metaBaseline.textContent = `y = ${anchor.y} px`;
  }

  controller.on('frameChange', frameData => renderFrame(frameData));
  controller.on('animationStart', e => updateActionButtonsHighlight(e.animation));

  charSelect.addEventListener('change', e => {
    switchActiveCharacter(e.target.value);
  });

  // Click canvas character to trigger primary power action!
  canvas.addEventListener('click', () => {
    if (!isDragging) {
      const char = config.characters[activeCharacterId];
      const primary = char?.primaryAction || 'attack';
      if (char?.animations[primary]) controller.play(primary);
    }
  });

  // Playback control buttons
  btnPlayPause.addEventListener('click', () => {
    if (controller.isPlaying) {
      controller.pause();
      btnPlayPause.textContent = '▶ Play';
      btnPlayPause.classList.remove('primary');
    } else {
      controller.resume();
      btnPlayPause.textContent = '⏸ Pause';
      btnPlayPause.classList.add('primary');
    }
  });

  btnStepPrev.addEventListener('click', () => {
    controller.stepFrame(-1);
    btnPlayPause.textContent = '▶ Play';
  });

  btnStepNext.addEventListener('click', () => {
    controller.stepFrame(1);
    btnPlayPause.textContent = '▶ Play';
  });

  sliderFps.addEventListener('input', e => {
    const fps = parseInt(e.target.value, 10);
    lblFps.textContent = `${fps} FPS`;
    controller.setFps(fps);
  });

  sliderScale.addEventListener('input', e => {
    currentScale = parseFloat(e.target.value);
    lblScale.textContent = `${currentScale.toFixed(1)}x (${Math.round(512 * currentScale)}x${Math.round(512 * currentScale)})`;
    canvas.style.transform = `scale(${currentScale})`;
  });

  chkAutonomous.addEventListener('change', e => {
    isAutonomous = e.target.checked;
    if (!isAutonomous && controller.currentAnimation?.name === 'run') {
      controller.play('idle');
    }
  });

  chkLoop.addEventListener('change', e => controller.setLoop(e.target.checked));
  chkDebug.addEventListener('change', e => {
    showDebug = e.target.checked;
    renderFrame(controller.getCurrentFrameData());
  });

  btnApplySeq.addEventListener('click', () => {
    const raw = txtSequence.value;
    const parts = raw.split(',').map(s => parseInt(s.trim(), 10)).filter(n => !isNaN(n));
    if (parts.length > 0) controller.setFrameSequence(parts);
  });

  btnResetSeq.addEventListener('click', () => {
    if (controller.currentAnimation) {
      const orig = activeCharDef.animations[controller.currentAnimation.name];
      if (orig) {
        controller.setFrameSequence(orig.frameSequence);
        txtSequence.value = orig.frameSequence.join(', ');
      }
    }
  });

  bgSelect.addEventListener('change', e => {
    stageWrapper.className = `stage-wrapper ${e.target.value}`;
  });

  canvas.addEventListener('mousedown', e => {
    isDragging = true;
    dragStart = { x: e.clientX - characterOffset.x, y: e.clientY - characterOffset.y };
  });

  window.addEventListener('mousemove', e => {
    if (isDragging) {
      characterOffset.x = e.clientX - dragStart.x;
      characterOffset.y = e.clientY - dragStart.y;
      renderFrame(controller.getCurrentFrameData());
    }
  });

  window.addEventListener('mouseup', () => {
    setTimeout(() => { isDragging = false; }, 50);
  });

  window.addEventListener('keydown', e => {
    const char = config.characters[activeCharacterId];
    const locomotion = char?.locomotionAnimation || 'run';
    const primary = char?.primaryAction || 'attack';
    const secondary = char?.secondaryAction || 'attack';

    if (e.key === 'c' || e.key === 'C') {
      const charKeys = Object.keys(config.characters || {});
      const currentIdx = charKeys.indexOf(activeCharacterId);
      const nextChar = charKeys[(currentIdx + 1) % charKeys.length];
      switchActiveCharacter(nextChar);
    } else if (e.code === 'Space' || e.key === 's' || e.key === 'S') {
      if (char?.animations[primary]) controller.play(primary);
    } else if (e.key === 'a' || e.key === 'A') {
      if (char?.animations[secondary]) controller.play(secondary);
    } else if (e.key === 'j' || e.key === 'J') {
      if (char?.animations['jump']) controller.play('jump');
    } else if (e.key === 'r' || e.key === 'R') {
      pickNewRunDestination();
      controller.play(locomotion);
    } else if (e.key === 'i' || e.key === 'I') {
      controller.play('idle');
    }
  });

  // Eye Health Elements
  const eyeHealthBubble = document.getElementById('eyeHealthBubble');
  const eyeHealthTitle = document.getElementById('eyeHealthTitle');
  const eyeHealthText = document.getElementById('eyeHealthText');
  const eyeHealthBar = document.getElementById('eyeHealthBar');
  const eyeHealthCountdown = document.getElementById('eyeHealthCountdown');
  const btnCloseEyeBubble = document.getElementById('btnCloseEyeBubble');
  const btnTestEyeBreak = document.getElementById('btnTestEyeBreak');
  const chkEyeHealth = document.getElementById('chkEyeHealth');
  const lblNextEyeBreak = document.getElementById('lblNextEyeBreak');

  // Eye Health State (20-20-20 Rule)
  let eyeHealthEnabled = true;
  let eyeBreakSecondsRemaining = 20 * 60; // 20 minutes
  let isEyeBreakActive = false;
  let eyeBreakSecondsLeft = 20;

  function triggerEyeBreak() {
    isEyeBreakActive = true;
    eyeBreakSecondsLeft = 20;

    const themeColor = activeCharDef?.themeColor || '#38bdf8';
    const title = activeCharDef?.eyeHealthHeader || `👁️ ${activeCharDef?.name || 'Pet'}: Eye Care Break`;
    const quote = activeCharDef?.eyeHealthQuote || '20 minutes of focus have passed! Rest your eyes 20 feet away for 20 seconds. ✨';

    eyeHealthBubble.style.borderColor = themeColor;
    eyeHealthTitle.style.color = themeColor;
    eyeHealthTitle.textContent = title;
    eyeHealthText.textContent = quote;
    eyeHealthBar.style.background = themeColor;

    eyeHealthBar.style.width = '100%';
    eyeHealthCountdown.textContent = 'Looking 20ft away... 20s remaining';
    eyeHealthBubble.classList.remove('hidden');
    controller.play('idle');
  }

  function dismissEyeBreak() {
    isEyeBreakActive = false;
    eyeBreakSecondsRemaining = 20 * 60;
    eyeHealthBubble.classList.add('hidden');
  }

  if (btnCloseEyeBubble) {
    btnCloseEyeBubble.addEventListener('click', dismissEyeBreak);
  }
  if (btnTestEyeBreak) {
    btnTestEyeBreak.addEventListener('click', triggerEyeBreak);
  }
  if (chkEyeHealth) {
    chkEyeHealth.addEventListener('change', e => {
      eyeHealthEnabled = e.target.checked;
      if (!eyeHealthEnabled && isEyeBreakActive) dismissEyeBreak();
    });
  }

  // 1-second interval for 20-20-20 eye health timer
  setInterval(() => {
    if (!eyeHealthEnabled) return;

    if (isEyeBreakActive) {
      eyeBreakSecondsLeft--;
      if (eyeBreakSecondsLeft > 0) {
        eyeHealthBar.style.width = `${(eyeBreakSecondsLeft / 20) * 100}%`;
        eyeHealthCountdown.textContent = `Looking 20ft away... ${eyeBreakSecondsLeft}s remaining`;
      } else {
        eyeHealthBar.style.width = '0%';
        eyeHealthCountdown.textContent = 'Eyes refreshed! Keep up the good work ✨';
        setTimeout(dismissEyeBreak, 2000);
      }
      return;
    }

    eyeBreakSecondsRemaining--;
    if (eyeBreakSecondsRemaining <= 0) {
      triggerEyeBreak();
    }

    if (lblNextEyeBreak) {
      const mins = Math.floor(eyeBreakSecondsRemaining / 60);
      const secs = eyeBreakSecondsRemaining % 60;
      lblNextEyeBreak.textContent = `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`;
    }
  }, 1000);

  // Initialize UI
  switchActiveCharacter(activeCharacterId);
});
