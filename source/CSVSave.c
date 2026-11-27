#include <stdlib.h>

#include "CSVSave.h"
#include "FileSet.h"
#include "CSVLineCount.h"

// 按 CSV 行号从 Kanmutsu_copy 里查回这一行目前的海域编号
// 表头行 没这艘船 都返回 -1
static int sea_of_row(int row) {
	if(CSVData[row][0] == NULL) {
		return -1;
	}
	int id = atoi(CSVData[row][0]);
	for(int i = 1; i < TureRows; i++) {
		if(Kanmutsu_copy[i].ID == id) {
			return Kanmutsu_copy[i].sea;
		}
	}
	return -1;
}

// 把当前海域信息覆盖写回最初读入的 CSV 文件
// 先写临时文件 写完整了再顶替原文件 免得写到一半出错把名单弄坏
int CSVSave() {
	if(TureRows <= 1) {
		printf("\033[33mCSVSave 名单没有读进来 不写回\033[0m\n");
		return 1;
	}

	char tmp_name[PATH_LEN + 8];
	char bak_name[PATH_LEN + 8];
	snprintf(tmp_name, sizeof(tmp_name), "%s.tmp", csv_path);
	snprintf(bak_name, sizeof(bak_name), "%s.bak", csv_path);

	// 表头列数 用来检查每行列数是否一致
	int columns = 0;
	while(columns < MAX_CLOS && CSVData[0][columns] != NULL) {
		columns++;
	}

	FILE *fp = fopen(tmp_name, "w");
	if(fp == NULL) {
		printf("\033[33mCSVSave 无法创建临时文件 %s\033[0m\n", tmp_name);
		printf("\033[33m本次海域改动没有存进 CSV\033[0m\n");
		return 1;
	}

	for(int i = 0; i < TureRows; i++) {
		int sea = (i == 0) ? -1 : sea_of_row(i);
		int j = 0;
		for(; j < MAX_CLOS && CSVData[i][j] != NULL; j++) {
			if(j > 0) {
				fputc(',', fp);
			}
			if(j == SEA_CLOS && sea >= 0) {
				fprintf(fp, "%d", sea);
			} else {
				fputs(CSVData[i][j], fp);
			}
		}

		// 列数对不上说明读入时有列被吞了 这时候写回去会错位
		if(j != columns) {
			printf("\033[33m第 %d 行有 %d 列 表头是 %d 列\033[0m\n", i, j, columns);
			printf("\033[33m为防止写坏名单 本次没有覆盖原文件\033[0m\n");
			fclose(fp);
			remove(tmp_name);
			return 1;
		}
		fputc('\n', fp);
	}

	if(fclose(fp) != 0) {
		printf("\033[33mCSVSave 临时文件关闭失败\033[0m\n");
		remove(tmp_name);
		return 1;
	}

	// 原文件先留一份 .bak 再把新文件顶上去
	remove(bak_name);
	if(rename(csv_path, bak_name) != 0) {
		printf("\033[33mCSVSave 无法备份原文件 %s\033[0m\n", csv_path);
		remove(tmp_name);
		return 1;
	}
	if(rename(tmp_name, csv_path) != 0) {
		printf("\033[31mCSVSave 新文件替换失败 原文件已放回\033[0m\n");
		rename(bak_name, csv_path);
		remove(tmp_name);
		return 1;
	}

	return 0;
}
