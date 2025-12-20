// 宏用于头文件保护 避免重复包含 宏通常大写定义
#ifndef CSVLineCount_H
#define CSVLineCount_H
#define _GNU_SOURCE

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

extern int TureRows;

int CSVLineCount();

#endif // CSVLineCount_H
