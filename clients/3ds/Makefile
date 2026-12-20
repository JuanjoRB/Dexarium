DEVKITPRO ?= /opt/devkitpro
MBEDTLS ?= build/mbedtls-mbedtls-3.6.5
export PATH := $(DEVKITPRO)/devkitARM/bin:$(DEVKITPRO)/tools/bin:$(PATH)
OUT = build/DexariumLink
CC3DS ?= $(DEVKITPRO)/devkitARM/bin/arm-none-eabi-gcc
MAKEROM ?= makerom
# Public builds use original artwork. Authorized local RGB565 blobs are opt-in.
COVER_SOURCE ?= build/placeholder-covers.rgb565
# Content comparison also catches source switches within GNU Make 3.81's
# one-second timestamp resolution. Propagate invalidation through packaging.
COVER_CHANGED := $(shell cmp -s "$(COVER_SOURCE)" build/covers.rgb565 || printf FORCE)
CRYPTO = $(addprefix $(MBEDTLS)/library/,bignum.c bignum_core.c chacha20.c chachapoly.c poly1305.c sha256.c platform_util.c constant_time.c)
FLAGS = -I. -I$(MBEDTLS)/include -DMBEDTLS_CONFIG_FILE='"crypto_config.h"' -O2 -ffunction-sections -fdata-sections
ARM = -march=armv6k -mtune=mpcore -mfloat-abi=hard -mtp=soft -mword-relocations -D__3DS__ -I$(DEVKITPRO)/libctru/include
all: $(OUT).3dsx $(OUT).cia
$(MBEDTLS)/library/%.c: | build/deps
	@test -f $@
build/deps:
	mkdir -p build
	curl -fsSL https://codeload.github.com/Mbed-TLS/mbedtls/tar.gz/refs/tags/mbedtls-3.6.5 -o build/tls.tar.gz
	echo "828ed5cde86688ff0c9de511cabd1598544006336759a75aa917cb2c58f1128f  build/tls.tar.gz" | shasum -a 256 -c -
	tar xzf build/tls.tar.gz -C build
	touch $@
$(OUT).elf: ui_state.h gpu_covers.s build/gpu-covers.h build/gpu-covers.bin lifecycle.c lifecycle.h icon_pixels.h theme.h render_format.h ui_gpu.c ui_gpu.h texture_layout.h covers.s build/covers.rgb565 manual.c manual.h scanner.c $(wildcard quirc/*) main.c displayfont.h games.c games.h save_read.c copy_catalog.c copy_catalog.h copy_ui.h restore.c restore.h restore_ui.h silver_restore.c title_layout.h network.c network.h return_copy.c return_copy.h wire.h crypto_config.h $(CRYPTO) Makefile $(COVER_CHANGED)
	$(CC3DS) $(ARM) $(FLAGS) -Wall -Wextra -specs=3dsx.specs -Wl,--gc-sections gpu_covers.s covers.s lifecycle.c ui_gpu.c main.c games.c save_read.c copy_catalog.c restore.c silver_restore.c network.c return_copy.c manual.c scanner.c $(wildcard quirc/*.c) $(CRYPTO) -L$(DEVKITPRO)/libctru/lib -lcitro2d -lcitro3d -lctru -lm -o $@
build/art: art.py
	mkdir -p build
	python3 art.py
	bannertool makesmdh -s "Dexarium Link" -l "Dexarium Link 3DS" -p Dexarium -i build/icon.png -o $(OUT).smdh
	bannertool makebanner -i build/banner.png -a build/silent.wav -o build/banner.bin
	touch $@
$(OUT).3dsx: $(OUT).elf build/art $(COVER_CHANGED)
	3dsxtool $< $@ --smdh=$(OUT).smdh
$(OUT).cia: $(OUT).elf build/art app.rsf $(COVER_CHANGED)
	$(MAKEROM) -f cia -target t -o $@ -elf $< -rsf app.rsf -icon $(OUT).smdh -banner build/banner.bin -ver 259 -DAPP_TITLE=DexLink -DAPP_PRODUCT_CODE=CTR-P-DXLM -DAPP_UNIQUE_ID=0xFDE16
build/vector: vector.c return_copy.c return_copy.h copy_catalog.c copy_catalog.h title_layout.h manual.c manual.h wire.h crypto_config.h $(CRYPTO)
	cc $(FLAGS) vector.c return_copy.c copy_catalog.c manual.c $(CRYPTO) -o $@


.PHONY: test-camera
test-camera:
	mkdir -p build
	cc -std=c11 -O2 -Itests/camera tests/camera/test.c -o build/camera-test
	./build/camera-test

.PHONY: test-texture
test-texture: build/covers.rgb565
	mkdir -p build
	cc -std=c11 -O2 tests/texture/test.c -o build/texture-test
	./build/texture-test build/covers.rgb565 build/cover-test.rgb565
	python3 tests/texture/verify.py

.PHONY: test-icon
test-icon:
	mkdir -p build
	cc -std=c11 -O2 tests/texture/icon.c -o build/icon-test
	./build/icon-test

.PHONY: test-lifecycle
test-lifecycle:
	mkdir -p build
	cc -std=c11 -O2 -Itests/lifecycle tests/lifecycle/test.c -o build/lifecycle-test
	./build/lifecycle-test

build/placeholder-covers.rgb565: placeholder_covers.py convert_covers.py
	mkdir -p build
	python3 placeholder_covers.py $@

.PHONY: FORCE
FORCE:
build/covers.rgb565: $(COVER_SOURCE) $(COVER_CHANGED)
	cp "$(COVER_SOURCE)" $@

build/gpu-covers.h: pack_covers.py build/covers.rgb565 $(COVER_CHANGED)
	mkdir -p build
	python3 pack_covers.py

# The header is written last by the single producer. Recover a deleted sibling
# without parallel recipes racing to generate the same pair (GNU Make 3.81 too).
build/gpu-covers.bin: build/gpu-covers.h
	@test -f $@ || python3 pack_covers.py

.PHONY: test-ui
test-ui: build/gpu-covers.h build/gpu-covers.bin
	mkdir -p build
	cc -std=c11 -O2 tests/ui/test.c -o build/ui-test
	./build/ui-test
	python3 tests/ui/convert.py
	python3 tests/texture/sheets.py

.PHONY: test-send
test-send: $(CRYPTO)
	mkdir -p build
	cc $(FLAGS) -Itests/send tests/send/test.c return_copy.c copy_catalog.c $(CRYPTO) -o build/send-test
	./build/send-test

.PHONY: test-covers
test-covers:
	python3 tests/covers/test.py

.PHONY: test-saves
test-saves:
	mkdir -p build
	cc -std=c11 -Wall -Wextra -Itests/saves tests/saves/test.c save_read.c -o build/save-read-test
	./build/save-read-test

.PHONY: test-return
test-return: $(CRYPTO)
	mkdir -p build
	cc -std=c11 -Wall -Wextra $(FLAGS) tests/return/test.c $(CRYPTO) -o build/return-test
	./build/return-test

.PHONY: test-return-network
test-return-network: $(CRYPTO)
	mkdir -p build
	cc $(FLAGS) -Itests/send tests/return/network.c return_copy.c copy_catalog.c $(CRYPTO) -o build/return-network-test
	./build/return-network-test


.PHONY: test-restore
test-restore: $(CRYPTO)
	mkdir -p build
	cc -std=c11 -Wall -Wextra $(FLAGS) -Itests/restore -DDEXARIUM_RESTORE_HOST_TEST tests/restore/test.c restore.c silver_restore.c return_copy.c copy_catalog.c $(CRYPTO) -o build/restore-test
	./build/restore-test
	cc -std=c11 -Wall -Wextra $(FLAGS) -Itests/restore tests/restore/test.c restore.c silver_restore.c return_copy.c copy_catalog.c $(CRYPTO) -o build/restore-locked-test
	./build/restore-locked-test

.PHONY: test-copies
test-copies: $(CRYPTO)
	mkdir -p build
	cc -std=c11 -Wall -Wextra $(FLAGS) tests/copies/test.c return_copy.c $(CRYPTO) -o build/copy-catalog-test
	./build/copy-catalog-test
