# ====================== 编译器配置 ======================
CC := gcc
CFLAGS := -Wall -Wextra -Werror -O2 -std=gnu11
CPPFLAGS := -I./include

# ====================== 目录配置 ======================
SRC_DIR := source
BUILD_DIR := build
TARGET := $(BUILD_DIR)/KCS.exe

# ====================== 文件查找 ======================
# 使用 shell 函数获取文件列表
SRCS := $(wildcard $(SRC_DIR)/*.c)
OBJS := $(patsubst $(SRC_DIR)/%.c,$(BUILD_DIR)/%.o,$(SRCS))

# ====================== 目标规则 ======================
.PHONY: all clean

all: $(TARGET)

# 链接目标程序
$(TARGET): $(OBJS)
	$(CC) $(OBJS) -o $@

# 编译 .c 文件到 .o 文件 - Windows 兼容版本
$(BUILD_DIR)/%.o: $(SRC_DIR)/%.c
	@if not exist $(BUILD_DIR) mkdir $(BUILD_DIR)
	$(CC) $(CFLAGS) $(CPPFLAGS) -c $< -o $@

# 清理生成的文件 - Windows 兼容版本
clean:
	@if exist $(BUILD_DIR) rmdir /S /Q $(BUILD_DIR)
	@echo 清理完成