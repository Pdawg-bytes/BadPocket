CONFIG := config.ini
BUILD_DIR := build
SRC_DIR := src
INCLUDE_DIR := include
DATA_DIR := data
ASSETS_DIR := assets
TOOLS_DIR := tools

PYTHON ?= python

PROJECT_NAME := $(shell $(PYTHON) -c "import configparser; c=configparser.ConfigParser(); c.read('$(CONFIG)'); print(c.get('project','name',fallback='pocketstation-template').strip().replace(' ','_'))")
PROJECT_TITLE := $(shell $(PYTHON) -c "import configparser; c=configparser.ConfigParser(); c.read('$(CONFIG)'); print(c.get('project','title',fallback='PocketStation Template').strip())")
PROJECT_FILE_ID := $(shell $(PYTHON) -c "import configparser; c=configparser.ConfigParser(); c.read('$(CONFIG)'); print(c.get('project','file_id',fallback='BISCEDP-0000TEMPLATE').strip())")

ifeq ($(wildcard $(BUILD_DIR)/assets.mk),)
$(shell $(PYTHON) $(TOOLS_DIR)/gen_assets.py --config $(CONFIG) --out-dir $(BUILD_DIR) >/dev/null 2>&1)
endif

-include $(BUILD_DIR)/assets.mk

OUTPUT := $(BUILD_DIR)/$(PROJECT_NAME)
ASSET_HEADER ?= $(BUILD_DIR)/assets.h

C_SRC := $(wildcard $(SRC_DIR)/*.c)
C_OBJ := $(patsubst $(SRC_DIR)/%.c,$(BUILD_DIR)/%.o,$(C_SRC))
ASM_SRC := $(SRC_DIR)/head.s

OBJ := $(BUILD_DIR)/head.o
OBJ += $(C_OBJ)
OBJ += $(DATA_OBJECTS)

CC = arm-none-eabi-gcc
LD = arm-none-eabi-ld
OBJCOPY = arm-none-eabi-objcopy
AS = arm-none-eabi-as

CFLAGS = -Os -ffunction-sections -fdata-sections -nostdlib -nostartfiles
CFLAGS += -fno-builtin -ffreestanding
CFLAGS += -march=armv4 -mtune=arm7tdmi
CFLAGS += -I$(INCLUDE_DIR) -I$(BUILD_DIR)

LDFLAGS = -T ldscript
ASFLAGS =
COPYFLAGS = -I binary -O elf32-littlearm

DATA_WILDCARD := $(wildcard $(DATA_DIR)/* $(DATA_DIR)/*/*)
ASSET_DEPS := $(CONFIG) $(DATA_WILDCARD)
ASSET_STAMP := $(BUILD_DIR)/assets.stamp

.PHONY: all clean prep

all: prep $(OUTPUT).elf $(OUTPUT).bin $(OUTPUT).mcs

prep: $(ASSET_STAMP) $(BUILD_DIR)

$(BUILD_DIR):
	@mkdir -p $(BUILD_DIR)

$(ASSET_STAMP): $(ASSET_DEPS)
	@$(PYTHON) $(TOOLS_DIR)/gen_assets.py --config $(CONFIG) --out-dir $(BUILD_DIR)
	@$(PYTHON) -c "import pathlib; pathlib.Path(r'$(ASSET_STAMP)').write_text('ok')"


$(BUILD_DIR)/%.o: $(SRC_DIR)/%.c $(ASSET_HEADER) $(ASSET_STAMP) | $(BUILD_DIR)
	$(CC) -c $(CFLAGS) $< -o $@

$(BUILD_DIR)/head.o: $(ASM_SRC) $(BUILD_DIR)/title.inc $(BUILD_DIR)/icon_metadata.s $(BUILD_DIR)/icon_data.s | $(BUILD_DIR)
	$(AS) $(ASFLAGS) $< -o $@

$(BUILD_DIR)/data/%.o: $(DATA_DIR)/% | $(BUILD_DIR)
	@mkdir -p $(dir $@)
	$(OBJCOPY) $(COPYFLAGS) $< $@

$(OUTPUT).elf: $(OBJ)
	$(LD) $(LDFLAGS) $^ -o $@

$(OUTPUT).bin: $(OUTPUT).elf
	$(OBJCOPY) -O binary $< $@
	@$(PYTHON) $(TOOLS_DIR)/mc_tools.py pad $@

$(OUTPUT).mcs: $(OUTPUT).bin
	@$(PYTHON) $(TOOLS_DIR)/mc_tools.py mcs $(PROJECT_FILE_ID) $< $@

clean:
	rm -rf $(BUILD_DIR)
